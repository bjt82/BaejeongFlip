// 배정플립 — 배정고등학교 플립시계 화면보호기 (Windows .scr)
// 빌드: build.bat (Windows) 또는 build.sh (Linux/Mono) 참고
// 인자:  /s  전체화면 실행   /c  설정 창   /p <hwnd>  미리보기 창
//        /install <초>  화면보호기로 지정   /uninstall  지정 해제
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BaejeongFlip
{
    // ───────────────────────── 진입점 ─────────────────────────
    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern bool LockWorkStation();

        [STAThread]
        static void Main(string[] args)
        {
            string mode = "/c", arg = null;
            // 업데이트 설치 파일이 새 파일을 시험해 볼 때 사용: 한 장 그려 보고 정상이면 0 으로 끝남
            if (args.Length > 0 && string.Equals(args[0], "/selftest", StringComparison.OrdinalIgnoreCase)) { Environment.Exit(SelfTest()); return; }
            if (args.Length > 0)
            {
                string a0 = args[0].Trim();
                // "/p:1234", "/p 1234", "-s" 등 모두 처리
                mode = a0.Length >= 2 ? a0.Substring(0, 2).ToLowerInvariant().Replace('-', '/') : a0.ToLowerInvariant();
                if (a0.Length > 3 && a0[2] == ':') arg = a0.Substring(3);
                else if (args.Length > 1) arg = args[1];
            }

            // 설치하기.bat / 제거하기.bat 에서 호출: 화면보호기로 지정 / 해제
            if (mode == "/i") { Register(arg); return; }
            if (mode == "/u") { Unregister(); return; }

            // 진단용: 설정대로 정보를 받아 결과 출력  (/fetch)
            // 진단용: 학교 이름으로 찾기 결과 출력  (/query 이름)
            if (mode == "/q" && args.Length > 2 && args[2] == "gui")      // 진단용: 학교 찾기 창만 띄움
            {
                Application.EnableVisualStyles();
                using (var f = new SchoolSearchForm(Settings.Load().NeisKey, arg ?? "")) f.ShowDialog();
                return;
            }
            if (mode == "/q")
            {
                foreach (var h in InfoService.SearchSchools(arg ?? "", Settings.Load().NeisKey))
                {
                    double la, lo; string where;
                    string pos = Geo.TryLocate(h.Address, out la, out lo, out where)
                        ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.0000},{1:0.0000} ({2})", la, lo, where) : "위치 못 찾음";
                    Console.WriteLine(h.Name + " | " + h.AtptName + " " + h.AtptCode + " | " + h.Code + " | " + h.Address + " | " + pos);
                }
                return;
            }

            if (mode == "/f")
            {
                InfoService.LoadCache();
                var fc = Settings.Load();
                if (arg == "all") fc.ShowWeather = fc.ShowSchedule = fc.ShowMeal = true;
                Console.WriteLine(InfoService.Refresh(fc, true));
                return;
            }

            // 개발용: 화면 없이 PNG로 한 장 그려보기  (/render 파일.png 너비 높이)
            if (mode == "/r")
            {
                RenderPng(args);
                return;
            }

            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            InfoService.LoadCache();
            Updater.LoadNotice();
            if (mode == "/s")
            {
                var cfg = Settings.Load();
                Perf.Init(cfg);
                InfoService.RefreshIfStale(cfg);
                foreach (var scr in Screen.AllScreens)
                    new SaverForm(scr.Bounds, cfg, IntPtr.Zero, cfg.BgMode == 1 ? cfg.RoleFor(scr.DeviceName) : 0).Show();
                Application.Run();
                // "/s /lock": 바로 가기·단축키로 직접 실행했을 때, 화면보호기가 끝나면 PC를 잠가 로그인 화면으로 넘김
                // (대기 시간으로 켜진 경우의 잠금은 Windows 가 처리하므로 이 옵션은 쓰지 않음)
                if (Array.Exists(args, a => string.Equals(a, "/lock", StringComparison.OrdinalIgnoreCase)))
                    try { LockWorkStation(); } catch { }
            }
            else if (mode == "/p")
            {
                long h;
                if (arg == null || !long.TryParse(arg, out h)) return;
                var f = new SaverForm(Rectangle.Empty, Settings.Load(), new IntPtr(h));
                Application.Run(f);
            }
            else
            {
                Application.Run(new ConfigForm());
            }
        }

        static int SelfTest()
        {
            try
            {
                var cfg = new Settings();
                using (var r = new ClockRenderer(cfg))
                {
                    r.Update(DateTime.Now, -100000);
                    using (var bmp = new Bitmap(480, 270))
                    using (var g = Graphics.FromImage(bmp)) r.Paint(g, new Rectangle(0, 0, 480, 270), 0);
                }
                var focusCfg = new Settings { DisplaySize = 1 };
                using (var r2 = new ClockRenderer(focusCfg))
                {
                    r2.Update(DateTime.Now, -100000);
                    using (var bmp2 = new Bitmap(480, 270))
                    using (var g2 = Graphics.FromImage(bmp2)) r2.Paint(g2, new Rectangle(0, 0, 480, 270), 0);
                }
                return 0;
            }
            catch { return 1; }
        }

        [DllImport("user32.dll")] static extern bool SystemParametersInfo(int action, int param, IntPtr pv, int winIni);
        const int SPI_SETSCREENSAVETIMEOUT = 15, SPI_SETSCREENSAVEACTIVE = 17, SPIF_UPDATE_AND_BROADCAST = 3;
        const string DesktopKey = @"Control Panel\Desktop";

        static void Register(string secondsArg)
        {
            int sec;
            if (secondsArg == null || !int.TryParse(secondsArg, out sec) || sec < 60) sec = 300;
            string self = Assembly.GetExecutingAssembly().Location;
            using (var k = Registry.CurrentUser.CreateSubKey(DesktopKey))
            {
                k.SetValue("SCRNSAVE.EXE", self, RegistryValueKind.String);
                k.SetValue("ScreenSaveActive", "1", RegistryValueKind.String);
                k.SetValue("ScreenSaveTimeOut", sec.ToString(), RegistryValueKind.String);
            }
            try
            {
                SystemParametersInfo(SPI_SETSCREENSAVEACTIVE, 1, IntPtr.Zero, SPIF_UPDATE_AND_BROADCAST);
                SystemParametersInfo(SPI_SETSCREENSAVETIMEOUT, sec, IntPtr.Zero, SPIF_UPDATE_AND_BROADCAST);
            }
            catch { }
        }

        static void Unregister()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(DesktopKey, true))
            {
                if (k == null) return;
                var cur = k.GetValue("SCRNSAVE.EXE") as string;
                if (cur != null && (cur.IndexOf("BaejeongFlip", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    cur.IndexOf("FlipClock", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    k.DeleteValue("SCRNSAVE.EXE", false);
                    k.SetValue("ScreenSaveActive", "0", RegistryValueKind.String);
                    try { SystemParametersInfo(SPI_SETSCREENSAVEACTIVE, 0, IntPtr.Zero, SPIF_UPDATE_AND_BROADCAST); } catch { }
                }
            }
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\BaejeongFlip", false); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\FlipClockSaver", false); } catch { }
        }

        // 그림 확인용 예시 데이터 (일정·급식은 배정고 2026년 11월 NEIS 실제 자료, 날씨는 예시 값)
        static InfoData SampleInfo(DateTime t, string icon)
        {
            var d = new InfoData { HasWeather = true, Temp = 14.3, TMin = 9, TMax = 17, Pop = 10, Icon = icon, WeatherAt = t.ToString("yyyyMMddHHmm") };
            d.Sky = icon == "sun" ? "맑음" : icon == "partly" ? "구름많음" : icon == "cloud" ? "흐림" : icon == "rain" ? "비" : icon == "snow" ? "눈" : icon == "thunder" ? "뇌우" : "안개";
            if (icon == "rain") d.Pop = 80;
            Func<string, string, string, SchoolEvent> E = (n, a, b) => new SchoolEvent { Name = n, Start = a, End = b };
            d.Events = new List<SchoolEvent> {
                E("수학여행(2학년)", "20261103", "20261105"), E("현장체험학습(1학년)", "20261105", "20261106"),
                E("수능 예비소집", "20261118", "20261118"), E("대학수학능력시험(3년)", "20261119", "20261119"),
                E("2차 정기시험(1,2년)", "20261214", "20261216") };
            d.Meals = new List<MealDay> {
                new MealDay { Date = "20261113", Kind = "중식", Menu = new List<string> { "현미밥", "백순두부찌개", "오리불고기", "감자채피망볶음", "고추튀김", "단호박튀김", "배추김치", "알마늘궁채장아찌" },
                              Allergy = new List<string> { "", "5.6.9.13", "5.6.13", "", "1.5.6", "1.5.6", "9", "6.13" } },   // 번호는 화면 확인용 예시
                new MealDay { Date = "20261113", Kind = "석식", Menu = new List<string> { "혼합잡곡밥", "떡국", "미트볼강정", "꽈리고추계란장조림", "생선까스/타르타르소스", "배추김치" },
                              Allergy = new List<string> { "", "5.6.16", "1.2.5.6.10", "1.5", "1.2.5.6.7", "9" } } };
            return d;
        }

        static void RenderPng(string[] args)
        {
            string file = args.Length > 1 ? args[1] : "preview.png";
            int w = args.Length > 2 ? int.Parse(args[2]) : 1920;
            int h = args.Length > 3 ? int.Parse(args[3]) : 1080;
            int flipAt = args.Length > 4 ? int.Parse(args[4]) : -1; // 넘김 중간 장면 확인용(ms)
            var cfg = new Settings();
            Perf.Light = args.Length > 26 && args[26] == "1";          // 그림 확인용: 가벼운 모드
            if (args.Length > 5) { cfg.H24 = args[5].Contains("24"); cfg.ShowSeconds = args[5].Contains("s"); cfg.ShowDate = args[5].Contains("d"); }
            var t = args.Length > 6 ? DateTime.Parse(args[6]) : new DateTime(2026, 11, 13, 21, 47, 58);
            // 9번째 인자: 표시할 정보 (w 날씨, s 일정, m 급식, 예: wsm) / 10번째: 날씨 아이콘
            cfg.ShowWeather = cfg.ShowSchedule = cfg.ShowMeal = false;
            if (args.Length > 8)
            {
                cfg.ShowWeather = args[8].Contains("w"); cfg.ShowSchedule = args[8].Contains("s"); cfg.ShowMeal = args[8].Contains("m");
                if (args.Length > 9 && args[9] == "cache") InfoService.LoadCache();
                else InfoService.SetForTest(SampleInfo(t, args.Length > 9 ? args[9] : "sun"));
            }
            if (args.Length > 13) { cfg.BgMode = 1; cfg.PhotoDir = args[13]; }
            if (args.Length > 14) cfg.PanelPos = int.Parse(args[14]);
            if (args.Length > 15) cfg.PanelSize = int.Parse(args[15]);
            if (args.Length > 16) cfg.DisplaySize = int.Parse(args[16]);
            if (args.Length > 17 && args[17] != "-") Updater.SetNoticeForTest(args[17]);
            if (args.Length > 18) cfg.AllergyMode = int.Parse(args[18]);
            if (args.Length > 19) cfg.AllergyMine = args[19];
            if (args.Length > 21) cfg.PhotoStyle = int.Parse(args[21]);
            if (args.Length > 22) cfg.PhotoFx = int.Parse(args[22]);
            int testRole = args.Length > 23 ? int.Parse(args[23]) : 0;
            if (args.Length > 24) cfg.PhotoFit = int.Parse(args[24]);
            if (args.Length > 20) { cfg.PhotoShowDate = args[20].Contains("d"); cfg.PhotoShowWeather = args[20].Contains("w"); cfg.PhotoShowSched = args[20].Contains("s"); cfg.PhotoShowMeal = args[20].Contains("m"); }
            using (var r = new ClockRenderer(cfg, testRole))
            {
                r.Update(t, -100000);
                if (args.Length > 7 && args[7] != "-") r.CornerOffsetMs = long.Parse(args[7]);
                if (args.Length > 10) r.RotOffsetMs = long.Parse(args[10]);
                if (args.Length > 11) cfg.FlipSpeedMs = int.Parse(args[11]);
                if (args.Length > 12) r.SwapOffsetMs = long.Parse(args[12]);
                long now = 0;
                if (flipAt >= 0) { r.Update(t.AddSeconds(1), 0); now = flipAt; }
                if (cfg.PhotoStyle == 2 && flipAt >= 0) PhotoTiles.FlipDemo = true;
                if (cfg.PhotoStyle == 1 && args.Length > 25) PhotoCollage.TestCards = int.Parse(args[25]);
                r.LoadPhotoNowForTest(new Size(w, h));
                using (var bmp = new Bitmap(w, h))
                using (var g = Graphics.FromImage(bmp))
                {
                    r.Paint(g, new Rectangle(0, 0, w, h), now);
                    bmp.Save(file, System.Drawing.Imaging.ImageFormat.Png);
                }
            }
        }
    }
}
