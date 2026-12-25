// 설정: 레지스트리(HKCU\Software\BaejeongFlip)에 저장·읽기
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
    // ───────────────────────── 설정 ─────────────────────────
    class Settings
    {
        public const string AppName = "배정플립", Version = "1.5.8";
        const string Key = @"Software\BaejeongFlip";
        const string OldKey = @"Software\FlipClockSaver";     // 이름을 바꾸기 전(플립시계) 설정 위치
        public bool H24 = true, ShowSeconds = false, ShowDate = true;
        // 급식 알레르기: 0 표시 안 함(기본), 1 번호, 2 이름, 3 끼니 요약 줄, 4 내 알레르기만. AllergyMine = 내 알레르기 번호들 ("2,9")
        public int AllergyMode = 0;
        public int AllergyLast = 2;                   // 껐다가 다시 켤 때 돌아갈 표시 방식 (1~4, 처음에는 이름)
        public string AllergyMine = "";
        public static readonly string[] AllergyNames = { "", "난류", "우유", "메밀", "땅콩", "대두", "밀", "고등어", "게", "새우", "돼지고기", "복숭아", "토마토", "아황산류", "호두", "닭고기", "쇠고기", "오징어", "조개류", "잣" };
        public int LightMode = 0;                     // 가벼운 모드: 0 자동, 1 켜기, 2 끄기
        public bool LightAuto = false;                // 자동 모드에서 이 PC 가 느려서 켜졌는지 (다음 실행부터 바로 적용)
        public bool ShowUpdateNotice = true;          // 새 버전이 있으면 모서리 문구와 설정 창에 알림 (하루 한 번 확인)
        public string LeftText = "배정고등학교", RightText = "교육연구부";
        // 학교 정보 (NEIS)
        public bool ShowSchedule = true, ShowMeal = true;
        public int RotateSec = 8;                     // 일정이 여러 건이면 이 간격(초)으로 넘김
        public int FlipSpeedMs = 600;                 // 일정 카드가 접혔다 펴지는 데 걸리는 시간(ms)
        public string NeisKey = "", AtptCode = "C10", SchoolCode = "7150136";
        // 날씨
        public bool ShowWeather = true;
        public int WeatherSource = 0;                 // 0: Open-Meteo, 1: 기상청 단기예보
        public string KmaKey = "", Lat = "35.1390", Lon = "129.0690";   // 기본: 배정고등학교 (부산 남구 문현동)
        // 배경: 0 검은 바탕, 1 사진 배경 + 작은 시계 판
        public int BgMode = 0;
        // 사진 배경에서 시계 판에 함께 보여 줄 정보 (기본: 시계만). 이미 사진 배경을 쓰던 PC는 지금 보이던 대로 유지
        public bool PhotoShowDate = false, PhotoShowWeather = false, PhotoShowSched = false, PhotoShowMeal = false;
        // 정보 받기가 필요한지: 기본 화면이나 사진 배경 중 한 곳이라도 쓰면 받는다
        public bool NeedWeather { get { return ShowWeather || (BgMode == 1 && PhotoShowWeather); } }
        public bool NeedSched { get { return ShowSchedule || (BgMode == 1 && PhotoShowSched); } }
        public bool NeedMeal { get { return ShowMeal || (BgMode == 1 && PhotoShowMeal); } }
        public string PhotoDir = "";
        public bool PhotoSub = true;
        public int PhotoSec = 30;
        public int PhotoFit = 2;                      // 0 화면 채우기(가장자리 잘림), 1 사진 전체 보이기, 2 자동(방향이 다르면 사진 전체 + 흐린 배경)
        public int PanelPos = 2;                      // 0 오른쪽 아래, 1 왼쪽 아래, 2 10분마다 번갈아
        public int PanelSize = 1;                     // 0 작게, 1 보통, 2 크게, 3 아주 작게 (귀퉁이에 시계만)
        public int PhotoStyle = 0;                    // 사진 보여 주는 방식: 0 한 장씩 넘기기, 1 콜라주, 2 플립 타일
        public string MonitorRoles = "";               // 모니터별 역할 "\\\\.\\DISPLAY1=1;\\\\.\\DISPLAY2=2" (0 시계와 사진, 1 시계만, 2 사진만, 3 검은 화면)
        public int PhotoFx = 0;                       // 한 장씩 넘길 때 효과: 0 부드럽게 겹치기, 1 옆으로 밀기, 2 천천히 확대
        public int DisplaySize = 0;                   // 0 기본 화면, 1 시계 중심 화면 (시계가 화면 높이의 약 70%)

        // 모니터 이름(예: \\.\DISPLAY2)에 정해 둔 역할. 정해 두지 않았으면 0(시계와 사진)
        public int RoleFor(string device)
        {
            foreach (var kv in ParseRoles(MonitorRoles)) if (string.Equals(kv.Key, device, StringComparison.OrdinalIgnoreCase)) return kv.Value;
            return 0;
        }

        public static List<KeyValuePair<string, int>> ParseRoles(string text)
        {
            var res = new List<KeyValuePair<string, int>>();
            foreach (var part in (text ?? "").Split(';'))
            {
                int eq = part.LastIndexOf('=');
                int r;
                if (eq > 0 && int.TryParse(part.Substring(eq + 1), out r) && r >= 0 && r <= 3)
                    res.Add(new KeyValuePair<string, int>(part.Substring(0, eq), r));
            }
            return res;
        }

        static int I(RegistryKey k, string n, int def) { try { var v = k.GetValue(n); return v == null ? def : Convert.ToInt32(v); } catch { return def; } }

        static bool B(RegistryKey k, string n, bool def) { try { var v = k.GetValue(n); return v == null ? def : Convert.ToInt32(v) != 0; } catch { return def; } }
        static string S(RegistryKey k, string n, string def) { var v = k.GetValue(n) as string; return v ?? def; }

        public static Settings Load()
        {
            var s = new Settings();
            MigrateOldSettings();
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(Key))
                {
                    if (k != null)
                    {
                        s.H24 = B(k, "H24", s.H24);
                        s.ShowSeconds = B(k, "ShowSeconds", s.ShowSeconds);
                        s.ShowDate = B(k, "ShowDate", s.ShowDate);
                        s.ShowUpdateNotice = B(k, "ShowUpdateNotice", s.ShowUpdateNotice);
                        s.LightMode = Math.Max(0, Math.Min(2, I(k, "LightMode", s.LightMode)));
                        s.LightAuto = B(k, "LightAuto", s.LightAuto);
                        s.AllergyMode = Math.Max(0, Math.Min(4, I(k, "AllergyMode", s.AllergyMode)));
                        s.AllergyMine = S(k, "AllergyMine", s.AllergyMine);
                        s.AllergyLast = Math.Max(1, Math.Min(4, I(k, "AllergyLast", s.AllergyLast)));
                        s.LeftText = S(k, "LeftText", s.LeftText);
                        s.RightText = S(k, "RightText", s.RightText);
                        s.ShowSchedule = B(k, "ShowSchedule", s.ShowSchedule);
                        s.ShowMeal = B(k, "ShowMeal", s.ShowMeal);
                        // 설정 버전 2부터 급식을 기본으로 켬: 이전 버전에서 저장된 "꺼짐"은 한 번만 켜 줌
                        int ver = Convert.ToInt32(k.GetValue("SettingsVersion", 1));
                        if (ver < 2) s.ShowMeal = true;
                        // 설정 버전 3부터 초 표시를 기본으로 끔: 이전 버전에서 저장된 값은 한 번만 끔
                        if (ver < 3) s.ShowSeconds = false;
                        try { s.RotateSec = Convert.ToInt32(k.GetValue("RotateSec", s.RotateSec)); } catch { }
                        try { s.FlipSpeedMs = Convert.ToInt32(k.GetValue("FlipSpeedMs", s.FlipSpeedMs)); } catch { }
                        s.NeisKey = ReadSecret(k, "NeisKeyEnc", "NeisKey");
                        s.AtptCode = S(k, "AtptCode", s.AtptCode);
                        s.SchoolCode = S(k, "SchoolCode", s.SchoolCode);
                        s.ShowWeather = B(k, "ShowWeather", s.ShowWeather);
                        try { s.WeatherSource = Convert.ToInt32(k.GetValue("WeatherSource", 0)); } catch { }
                        s.KmaKey = ReadSecret(k, "KmaKeyEnc", "KmaKey");
                        s.Lat = S(k, "Lat", s.Lat);
                        s.Lon = S(k, "Lon", s.Lon);
                        s.BgMode = I(k, "BgMode", s.BgMode);
                        s.PhotoStyle = Math.Max(0, Math.Min(2, I(k, "PhotoStyle", s.PhotoStyle)));
                        s.PhotoFx = Math.Max(0, Math.Min(2, I(k, "PhotoFx", s.PhotoFx)));
                        s.MonitorRoles = S(k, "MonitorRoles", s.MonitorRoles);
                        // 사진 배경에 보일 정보: 저장된 값이 있으면 그대로, 없으면(이전 버전에서 올라온 경우)
                        // 이미 사진 배경을 쓰던 PC는 지금 보이던 대로, 아니면 시계만
                        bool oldPhoto = s.BgMode == 1;
                        s.PhotoShowDate = B(k, "PhotoShowDate", oldPhoto && s.ShowDate);
                        s.PhotoShowWeather = B(k, "PhotoShowWeather", oldPhoto && s.ShowWeather);
                        s.PhotoShowSched = B(k, "PhotoShowSched", oldPhoto && s.ShowSchedule);
                        s.PhotoShowMeal = B(k, "PhotoShowMeal", oldPhoto && s.ShowMeal);
                        s.PhotoDir = S(k, "PhotoDir", s.PhotoDir);
                        s.PhotoSub = B(k, "PhotoSub", s.PhotoSub);
                        s.PhotoSec = I(k, "PhotoSec", s.PhotoSec);
                        s.PhotoFit = I(k, "PhotoFit", s.PhotoFit);
                        s.PanelPos = I(k, "PanelPos", s.PanelPos);
                        s.PanelSize = I(k, "PanelSize", s.PanelSize);
                        s.DisplaySize = I(k, "DisplaySize", s.DisplaySize);
                    }
                }
            }
            catch { }
            // 인증키가 비어 있으면 설치 폴더의 키 파일을 한 번 읽어 암호화 저장하고, 파일은 지움
            //   neis-key.txt : NEIS 교육정보 개방 포털 인증키
            //   kma-key.txt  : 공공데이터포털 기상청 단기예보 인증키 (함께 설치되면 날씨 서버를 기상청으로)
            string nk = ReadKeyFile("neis-key.txt");
            if (string.IsNullOrEmpty(s.NeisKey) && nk.Length > 0) { s.NeisKey = nk; StoreSecret("NeisKeyEnc", "NeisKey", nk); }
            string kk = ReadKeyFile("kma-key.txt");
            if (string.IsNullOrEmpty(s.KmaKey) && kk.Length > 0)
            {
                s.KmaKey = kk; StoreSecret("KmaKeyEnc", "KmaKey", kk);
                s.WeatherSource = 1;
                try { using (var k = Registry.CurrentUser.CreateSubKey(Key)) k.SetValue("WeatherSource", 1, RegistryValueKind.DWord); } catch { }
            }
            return s;
        }

        // ── 인증키 보호: Windows 사용자 계정 암호화(DPAPI). 같은 PC의 같은 사용자만 풀 수 있음 ──
        static readonly byte[] Entropy = System.Text.Encoding.UTF8.GetBytes("BaejeongFlip.v1");

        static string Protect(string plain)
        {
            var data = System.Security.Cryptography.ProtectedData.Protect(System.Text.Encoding.UTF8.GetBytes(plain), Entropy,
                System.Security.Cryptography.DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(data);
        }

        static string Unprotect(string b64)
        {
            try
            {
                var data = System.Security.Cryptography.ProtectedData.Unprotect(Convert.FromBase64String(b64), Entropy,
                    System.Security.Cryptography.DataProtectionScope.CurrentUser);
                return System.Text.Encoding.UTF8.GetString(data);
            }
            catch { return ""; }
        }

        // 암호화 값을 읽고, 예전 버전의 평문 값이 남아 있으면 암호화해서 옮긴 뒤 평문은 지움
        static string ReadSecret(RegistryKey k, string encName, string plainName)
        {
            var enc = k.GetValue(encName) as string;
            if (!string.IsNullOrEmpty(enc)) return Unprotect(enc);
            var plain = k.GetValue(plainName) as string;
            if (!string.IsNullOrEmpty(plain)) { StoreSecret(encName, plainName, plain); return plain; }
            return "";
        }

        static void StoreSecret(string encName, string plainName, string value)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(Key))
                {
                    if (string.IsNullOrEmpty(value)) k.DeleteValue(encName, false);
                    else k.SetValue(encName, Protect(value), RegistryValueKind.String);
                    k.DeleteValue(plainName, false);
                }
            }
            catch { }
        }

        // 설치 폴더의 키 파일을 읽고 바로 지움 (이미 키가 저장돼 있어도 남은 파일은 정리)
        static string ReadKeyFile(string name)
        {
            try
            {
                string dir = System.IO.Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                string f = System.IO.Path.Combine(dir, name);
                if (System.IO.File.Exists(f))
                {
                    string key = System.IO.File.ReadAllText(f).Trim();
                    try { System.IO.File.Delete(f); } catch { }
                    return key;
                }
            }
            catch { }
            return "";
        }

        // 예전 이름(플립시계)으로 저장된 설정을 한 번만 옮겨 옴
        static void MigrateOldSettings()
        {
            try
            {
                using (var nk = Registry.CurrentUser.OpenSubKey(Key))
                    if (nk != null) return;
                using (var ok = Registry.CurrentUser.OpenSubKey(OldKey))
                {
                    if (ok == null) return;
                    using (var nk = Registry.CurrentUser.CreateSubKey(Key))
                        foreach (var name in ok.GetValueNames())
                            nk.SetValue(name, ok.GetValue(name), ok.GetValueKind(name));
                }
                Registry.CurrentUser.DeleteSubKeyTree(OldKey, false);
            }
            catch { }
        }

        // 자동 가벼운 모드 판정 결과만 따로 저장 (다른 설정은 건드리지 않음)
        public static void SaveLightAuto(bool v)
        {
            try { using (var k = Registry.CurrentUser.CreateSubKey(Key)) k.SetValue("LightAuto", v ? 1 : 0, RegistryValueKind.DWord); } catch { }
        }

        public void Save()
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(Key))
                {
                    k.SetValue("SettingsVersion", 3, RegistryValueKind.DWord);
                    k.SetValue("H24", H24 ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("ShowSeconds", ShowSeconds ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("ShowDate", ShowDate ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("ShowUpdateNotice", ShowUpdateNotice ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("LightMode", LightMode, RegistryValueKind.DWord);
                    k.SetValue("LightAuto", LightAuto ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("AllergyMode", AllergyMode, RegistryValueKind.DWord);
                    k.SetValue("AllergyMine", AllergyMine ?? "", RegistryValueKind.String);
                    k.SetValue("AllergyLast", AllergyLast, RegistryValueKind.DWord);
                    k.SetValue("LeftText", LeftText ?? "", RegistryValueKind.String);
                    k.SetValue("RightText", RightText ?? "", RegistryValueKind.String);
                    k.SetValue("ShowSchedule", ShowSchedule ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("ShowMeal", ShowMeal ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("RotateSec", RotateSec, RegistryValueKind.DWord);
                    k.SetValue("FlipSpeedMs", FlipSpeedMs, RegistryValueKind.DWord);
                    k.SetValue("AtptCode", AtptCode ?? "", RegistryValueKind.String);
                    k.SetValue("SchoolCode", SchoolCode ?? "", RegistryValueKind.String);
                    k.SetValue("ShowWeather", ShowWeather ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("WeatherSource", WeatherSource, RegistryValueKind.DWord);
                    k.SetValue("Lat", Lat ?? "", RegistryValueKind.String);
                    k.SetValue("Lon", Lon ?? "", RegistryValueKind.String);
                    k.SetValue("BgMode", BgMode, RegistryValueKind.DWord);
                    k.SetValue("PhotoStyle", PhotoStyle, RegistryValueKind.DWord);
                    k.SetValue("PhotoFx", PhotoFx, RegistryValueKind.DWord);
                    k.SetValue("MonitorRoles", MonitorRoles ?? "", RegistryValueKind.String);
                    k.SetValue("PhotoShowDate", PhotoShowDate ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("PhotoShowWeather", PhotoShowWeather ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("PhotoShowSched", PhotoShowSched ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("PhotoShowMeal", PhotoShowMeal ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("PhotoDir", PhotoDir ?? "", RegistryValueKind.String);
                    k.SetValue("PhotoSub", PhotoSub ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("PhotoSec", PhotoSec, RegistryValueKind.DWord);
                    k.SetValue("PhotoFit", PhotoFit, RegistryValueKind.DWord);
                    k.SetValue("PanelPos", PanelPos, RegistryValueKind.DWord);
                    k.SetValue("PanelSize", PanelSize, RegistryValueKind.DWord);
                    k.SetValue("DisplaySize", DisplaySize, RegistryValueKind.DWord);
                    // 인증키는 암호화해서 저장 (평문 값은 남기지 않음)
                    if (string.IsNullOrEmpty(NeisKey)) k.DeleteValue("NeisKeyEnc", false); else k.SetValue("NeisKeyEnc", Protect(NeisKey), RegistryValueKind.String);
                    if (string.IsNullOrEmpty(KmaKey)) k.DeleteValue("KmaKeyEnc", false); else k.SetValue("KmaKeyEnc", Protect(KmaKey), RegistryValueKind.String);
                    k.DeleteValue("NeisKey", false);
                    k.DeleteValue("KmaKey", false);
                }
            }
            catch { }
        }
    }
}
