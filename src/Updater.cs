using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace BaejeongFlip
{
    // 한 번 눌러 업데이트: GitHub 릴리스에서 새 설치 파일을 받아 검증하고 조용히 설치한다.
    //  - 최신 버전 확인은 GitHub API 대신 "releases/latest" 주소의 이동(redirect)만 읽는다 (호출 횟수 제한 없음)
    //  - 받은 Setup.exe 는 릴리스의 SHA256SUMS.txt 와 대조해 일치할 때만 실행한다
    //  - 설치 파일의 /UPDATE 모드는 새 파일을 시험 실행해 보고, 실패하면 이전 파일로 되돌린다
    static class Updater
    {
        public const string Repo = "bjt82/BaejeongFlip";
        static string Base { get { return "https://github.com/" + Repo; } }

        // ── 새 버전 알림: 하루에 한 번만 확인해 결과를 레지스트리에 저장 (화면보호기·설정 창이 읽어 표시) ──
        const string NoticeKey = @"Software\BaejeongFlip";
        static readonly TimeSpan CheckEvery = TimeSpan.FromHours(24), RetryEvery = TimeSpan.FromHours(6);
        static string noticeLatest;                 // 마지막으로 확인된 최신 버전
        static long lastCheckTicks = -1;            // 마지막 확인 시각 (UTC ticks), -1 = 아직 읽지 않음
        static int checking;

        // 설치된 버전보다 새 버전이 확인되어 있으면 그 버전, 없으면 null
        public static string PendingVersion
        {
            get { var v = noticeLatest; return !string.IsNullOrEmpty(v) && IsNewer(v, Settings.Version) ? v : null; }
        }

        public static void LoadNotice()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(NoticeKey))
                {
                    if (k == null) return;
                    noticeLatest = k.GetValue("UpdateLatest") as string;
                    long t; if (long.TryParse(k.GetValue("UpdateCheckedAt") as string, out t)) lastCheckTicks = t;
                }
            }
            catch { }
        }

        // 설정 창이나 업데이트 버튼으로 확인한 결과를 기록 (모서리 문구에 바로 반영)
        public static void Remember(string latest)
        {
            noticeLatest = latest;
            Save(latest, DateTime.UtcNow.Ticks);
        }

        public static void SetNoticeForTest(string v) { noticeLatest = v; }

        static void Save(string latest, long ticks)
        {
            lastCheckTicks = ticks;
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(NoticeKey))
                {
                    if (latest != null) k.SetValue("UpdateLatest", latest, RegistryValueKind.String);
                    k.SetValue("UpdateCheckedAt", ticks.ToString(), RegistryValueKind.String);
                }
            }
            catch { }
        }

        // 화면보호기가 켜져 있는 동안 1분마다 불리지만, 실제 확인은 마지막 확인 후 24시간이 지났을 때 한 번만 한다.
        // 실패하면(인터넷 끊김, GitHub 차단) 아무것도 표시하지 않고 6시간 뒤에 다시 시도한다.
        public static void CheckIfStale(Settings cfg)
        {
            if (!cfg.ShowUpdateNotice) return;
            if (lastCheckTicks < 0) LoadNotice();
            if (lastCheckTicks >= 0)
            {
                var last = new DateTime(lastCheckTicks, DateTimeKind.Utc);
                var now = DateTime.UtcNow;
                if (last > now || now - last < CheckEvery) return;   // 시계가 거꾸로 간 경우도 건너뜀
            }
            if (Interlocked.CompareExchange(ref checking, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    string err; string v = CheckLatest(out err);
                    if (v != null) { noticeLatest = v; Save(v, DateTime.UtcNow.Ticks); }
                    else Save(null, (DateTime.UtcNow - CheckEvery + RetryEvery).Ticks);
                }
                catch { }
                finally { Interlocked.Exchange(ref checking, 0); }
            });
        }

        static void Prepare()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }   // TLS 1.2
        }

        // 최신 릴리스 버전 (예: "1.5"). 실패하면 null 이고 error 에 이유가 들어간다.
        public static string CheckLatest(out string error)
        {
            error = null;
            Prepare();
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(Base + "/releases/latest");
                req.AllowAutoRedirect = false;
                req.Method = "HEAD";
                req.UserAgent = "BaejeongFlip-Updater";
                req.Timeout = 15000;
                using (var res = (HttpWebResponse)req.GetResponse())
                {
                    string loc = res.Headers["Location"];
                    return ParseTag(loc, out error);
                }
            }
            catch (WebException ex)
            {
                var r = ex.Response as HttpWebResponse;
                if (r != null && (int)r.StatusCode >= 300 && (int)r.StatusCode < 400)
                    return ParseTag(r.Headers["Location"], out error);
                error = "인터넷에 연결할 수 없습니다 (" + ex.Message + ")";
                return null;
            }
            catch (Exception ex) { error = ex.Message; return null; }
        }

        static string ParseTag(string loc, out string error)
        {
            error = null;
            int i = loc == null ? -1 : loc.LastIndexOf("/tag/", StringComparison.Ordinal);
            if (i < 0) { error = "릴리스 정보를 찾을 수 없습니다."; return null; }
            string tag = loc.Substring(i + 5).Trim().TrimStart('v', 'V');
            if (tag.Length == 0) { error = "릴리스 정보를 읽을 수 없습니다."; return null; }
            return tag;
        }

        // latest 가 current 보다 새 버전이면 true (점으로 나뉜 숫자 비교)
        public static bool IsNewer(string latest, string current)
        {
            var a = latest.Split('.'); var b = current.Split('.');
            for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
            {
                int x = 0, y = 0;
                if (i < a.Length) int.TryParse(a[i], out x);
                if (i < b.Length) int.TryParse(b[i], out y);
                if (x != y) return x > y;
            }
            return false;
        }

        static string UpdateDir
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"BaejeongFlip\update");
            }
        }

        // 설치 파일을 받아 검증하고 실행한다. 성공하면 null, 실패하면 이유를 돌려준다.
        // report: 진행 상황 문구 (백그라운드 스레드에서 호출됨)
        public static string DownloadAndStart(string version, Action<string> report)
        {
            Prepare();
            string name = "BaejeongFlip-" + version + "-Setup.exe";
            string rel = Base + "/releases/download/v" + version + "/";
            try
            {
                Directory.CreateDirectory(UpdateDir);
                string exe = Path.Combine(UpdateDir, name);
                string sums = Path.Combine(UpdateDir, "SHA256SUMS.txt");
                foreach (var f in Directory.GetFiles(UpdateDir)) { try { File.Delete(f); } catch { } }

                report("확인 파일을 받는 중…");
                using (var wc = new WebClient())
                {
                    wc.Headers["User-Agent"] = "BaejeongFlip-Updater";
                    wc.DownloadFile(rel + "SHA256SUMS.txt", sums);
                    report("새 버전을 받는 중…");
                    wc.DownloadFile(rel + Uri.EscapeDataString(name), exe);
                }

                report("파일을 검증하는 중…");
                string want = FindHash(File.ReadAllText(sums, Encoding.UTF8), name);
                if (want == null) return "확인 파일에 " + name + " 의 값이 없어 업데이트를 중단했습니다.";
                string got = Sha256(exe);
                if (!string.Equals(want, got, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(exe); } catch { }
                    return "받은 파일이 올바르지 않아(검증 실패) 업데이트를 중단했습니다.";
                }

                report("설치하는 중… (설정 창이 곧 닫힙니다)");
                Process.Start(new ProcessStartInfo(exe, "/S /UPDATE") { UseShellExecute = false, WorkingDirectory = UpdateDir });
                return null;
            }
            catch (WebException ex)
            {
                var r = ex.Response as HttpWebResponse;
                if (r != null && r.StatusCode == HttpStatusCode.NotFound)
                    return "v" + version + " 릴리스에 설치 파일이 아직 없습니다. 잠시 후 다시 시도해 주세요.";
                return "받기에 실패했습니다: " + ex.Message;
            }
            catch (Exception ex) { return "업데이트에 실패했습니다: " + ex.Message; }
        }

        static string FindHash(string text, string name)
        {
            foreach (var raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length < 66) continue;
                string hash = line.Substring(0, 64);
                string file = line.Substring(64).Trim().TrimStart('*');
                if (string.Equals(file, name, StringComparison.OrdinalIgnoreCase)) return hash;
            }
            return null;
        }

        static string Sha256(string path)
        {
            using (var s = File.OpenRead(path))
            using (var h = SHA256.Create())
            {
                var b = h.ComputeHash(s);
                var sb = new StringBuilder();
                foreach (var x in b) sb.Append(x.ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
