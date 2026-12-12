// 설정 창 (탭: 화면 / 배경 / 학교·날씨 정보 / 업데이트)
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
    // ───────────────────────── 설정 창 ─────────────────────────
    class ConfigForm : Form
    {
        CheckBox c24, cSec, cDate, cSched, cMeal, cWeather, cNotice;
        CheckBox cAlOn, cPhDate, cPhWeather, cPhSched, cPhMeal;
        ComboBox cStyle, cFx;
        readonly List<ComboBox> monCombos = new List<ComboBox>();
        readonly List<string> monDevices = new List<string>();
        static readonly int[] PanelSizeVals = { 3, 0, 1, 2 };      // 표시 순서: 아주 작게, 작게, 보통, 크게
        RadioButton[] rAllergy = new RadioButton[4];      // 번호, 이름, 끼니 요약 줄, 내 알레르기만 (표시 방식 1~4)
        CheckBox[] cMine = new CheckBox[20];
        TextBox tL, tR, tNeis, tAtpt, tSchool, tKma, tLat, tLon;
        Label lNeisState, lKmaState;
        RadioButton rPhoto;
        TextBox tDir;
        CheckBox cSub;
        ComboBox cPhotoSec, cFit, cPos, cPSize, cDisp, cLight;
        static readonly int[] PhotoSecChoices = { 10, 30, 60, 300, 600 };
        static readonly string[] PhotoSecNames = { "10초", "30초", "1분", "5분", "10분" };

        static ComboBox Combo(int x, int y, int w, string[] items, int sel, int def)
        {
            var c = new ComboBox { Left = x, Top = y, Width = w, DropDownStyle = ComboBoxStyle.DropDownList };
            c.Items.AddRange(items);
            c.SelectedIndex = sel >= 0 && sel < items.Length ? sel : def;
            return c;
        }
        bool clearNeis, clearKma;

        // 인증키 입력칸: 저장된 키는 보여 주지 않음. 새 키를 입력하면 교체, 비워 두면 그대로 유지
        static TextBox SecretBox(int x, int y, int w) { return new TextBox { Left = x, Top = y, Width = w, UseSystemPasswordChar = true }; }
        static string StateText(string key) { return string.IsNullOrEmpty(key) ? "없음" : "● 저장됨"; }
        RadioButton rMeteo, rKma;
        ComboBox cRot;
        static readonly int[] RotChoices = { 5, 8, 15, 30 };
        ComboBox cSpeed;
        static readonly int[] SpeedChoices = { 250, 400, 600, 1000, 1600 };
        static readonly string[] SpeedNames = { "아주 빠르게 (0.25초)", "빠르게 (0.4초)", "보통 (0.6초)", "천천히 (1초)", "아주 천천히 (1.6초)" };

        static Label L(string t, int x, int y) { return new Label { Text = t, Left = x, Top = y + 3, AutoSize = true }; }
        static TextBox T(string t, int x, int y, int w) { return new TextBox { Text = t, Left = x, Top = y, Width = w }; }
        static CheckBox C(string t, bool v, int x, int y) { return new CheckBox { Text = t, Checked = v, Left = x, Top = y, AutoSize = true }; }
        static LinkLabel Link(string text, string url, int x, int y)
        {
            var l = new LinkLabel { Text = text, Left = x, Top = y, AutoSize = true };
            l.LinkClicked += (s, e) => { try { Process.Start(url); } catch { } };
            return l;
        }

        public ConfigForm()
        {
            var cfg = Settings.Load();
            Text = Settings.AppName + " " + Settings.Version + " 설정";
            Font = new Font("Malgun Gothic", 9.5f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(548, 596);

            var gClock = new GroupBox { Text = "시계", Left = 12, Top = 8, Width = 496, Height = 94 };
            cDisp = Combo(100, 58, 250, new[] { "기본 화면", "시계 중심 화면 (시계를 화면의 70%로)" }, cfg.DisplaySize, 0);
            gClock.Controls.AddRange(new Control[] {
                c24 = C("24시간 형식", cfg.H24, 16, 26), cSec = C("초 표시", cfg.ShowSeconds, 150, 26), cDate = C("날짜·요일 표시", cfg.ShowDate, 260, 26),
                L("화면 크기", 16, 58), cDisp,
                new Label { Text = "가로·세로 자동", Left = 360, Top = 61, AutoSize = true, ForeColor = SystemColors.GrayText } });

            var gCorner = new GroupBox { Text = "모서리 문구 (10분마다 자리 이동, 비우면 숨김)", Left = 12, Top = 110, Width = 496, Height = 62 };
            gCorner.Controls.AddRange(new Control[] {
                L("학교", 16, 26), tL = T(cfg.LeftText, 60, 26, 170), L("부서", 250, 26), tR = T(cfg.RightText, 294, 26, 186) });

            // 가벼운 모드: 오래된 PC 에서 끊기지 않도록 사진 연출과 다시 그리는 횟수를 줄임
            var gPerf = new GroupBox { Text = "가벼운 모드 (오래된 PC용)", Left = 12, Top = 180, Width = 496, Height = 52 };
            cLight = Combo(16, 20, 96, new[] { "자동", "항상 켜기", "끄기" }, cfg.LightMode, 0);
            gPerf.Controls.AddRange(new Control[] { cLight, new Label { Text = cfg.LightMode == 0 && cfg.LightAuto ? "이 PC가 느려서 자동으로 켜져 있습니다" : "사진 연출을 줄여 끊김을 막습니다 (자동: PC가 느리면 켜짐)", Left = 122, Top = 24, Width = 366, Height = 18, ForeColor = SystemColors.GrayText } });

            // 급식 알레르기 표시: 체크해야 세부 옵션이 나온다 (기본: 표시 안 함)
            const int AlCollapsed = 52, AlExpanded = 264;
            var gAl = new GroupBox { Text = "급식 알레르기", Left = 12, Top = 240, Width = 496, Height = cfg.AllergyMode > 0 ? AlExpanded : AlCollapsed };
            cAlOn = C("급식 알레르기 표시 (기본: 표시 안 함)", cfg.AllergyMode > 0, 16, 22);
            var pAl = new Panel { Left = 4, Top = 48, Width = 488, Height = AlExpanded - 52, Visible = cfg.AllergyMode > 0 };
            string[] alNames = { "번호", "이름", "끼니 요약 줄", "내 알레르기만" };
            int[] alX = { 12, 88, 166, 290 }, alW = { 70, 70, 118, 130 };
            int selMode = cfg.AllergyMode > 0 ? cfg.AllergyMode : cfg.AllergyLast;
            for (int ai = 0; ai < 4; ai++)
            {
                rAllergy[ai] = new RadioButton { Text = alNames[ai], Left = alX[ai], Top = 2, Width = alW[ai], Height = 24, Checked = selMode == ai + 1 };
                pAl.Controls.Add(rAllergy[ai]);
            }
            pAl.Controls.Add(new Label { Text = "내 알레르기: 고른 항목은 붉게 강조됩니다.", Left = 12, Top = 32, Width = 464, Height = 18, ForeColor = SystemColors.GrayText });
            pAl.Controls.Add(new Label { Text = "\"내 알레르기만\"은 고른 항목이 든 메뉴에만 이름을 표시합니다.", Left = 12, Top = 48, Width = 464, Height = 18, ForeColor = SystemColors.GrayText });
            var mineSet = new HashSet<int>();
            foreach (var part in (cfg.AllergyMine ?? "").Split(',')) { int mn; if (int.TryParse(part.Trim(), out mn) && mn >= 1 && mn <= 19) mineSet.Add(mn); }
            for (int ai = 1; ai <= 19; ai++)
            {
                int col = (ai - 1) % 5, row = (ai - 1) / 5;
                cMine[ai] = new CheckBox { Text = ai + " " + Settings.AllergyNames[ai], Left = 12 + col * 94, Top = 74 + row * 24, Width = 92, Height = 22, Checked = mineSet.Contains(ai) };
                pAl.Controls.Add(cMine[ai]);
            }
            pAl.Controls.Add(new Label { Text = "알레르기 정보는 NEIS 급식 자료를 그대로 보여 줍니다.", Left = 12, Top = 174, Width = 464, Height = 18, ForeColor = SystemColors.GrayText });
            pAl.Controls.Add(new Label { Text = "조리 사정에 따라 달라질 수 있으니 참고용으로만 봐 주세요.", Left = 12, Top = 190, Width = 464, Height = 18, ForeColor = SystemColors.GrayText });
            cAlOn.CheckedChanged += (s, e) =>
            {
                pAl.Visible = cAlOn.Checked;
                gAl.Height = cAlOn.Checked ? AlExpanded : AlCollapsed;
            };
            gAl.Controls.AddRange(new Control[] { cAlOn, pAl });

            Button bNeisClear, bKmaClear, bFind;
            var gSchool = new GroupBox { Text = "학교 정보 · NEIS 교육정보 개방 포털", Left = 12, Top = 8, Width = 496, Height = 218 };
            cRot = new ComboBox { Left = 120, Top = 80, Width = 90, DropDownStyle = ComboBoxStyle.DropDownList };
            cSpeed = new ComboBox { Left = 350, Top = 80, Width = 130, DropDownStyle = ComboBoxStyle.DropDownList };
            for (int si = 0; si < SpeedChoices.Length; si++) cSpeed.Items.Add(SpeedNames[si]);
            int spi = Array.IndexOf(SpeedChoices, cfg.FlipSpeedMs);
            cSpeed.SelectedIndex = spi >= 0 ? spi : 2;
            foreach (var sec in RotChoices) cRot.Items.Add(sec + "초");
            int ri = Array.IndexOf(RotChoices, cfg.RotateSec);
            cRot.SelectedIndex = ri >= 0 ? ri : 1;
            gSchool.Controls.AddRange(new Control[] {
                cSched = C("학사일정 (시계 위, 오늘 일정과 다가오는 일정)", cfg.ShowSchedule, 16, 24),
                cMeal = C("급식 메뉴 (날짜 아래, 시간에 맞춰 중식/석식)", cfg.ShowMeal, 16, 50),
                L("넘김 간격", 34, 80), cRot,
                L("넘김 속도", 270, 80), cSpeed,
                L("교육청 코드", 16, 114), tAtpt = T(cfg.AtptCode, 110, 114, 60),
                L("학교 코드", 196, 114), tSchool = T(cfg.SchoolCode, 270, 114, 90),
                bFind = new Button { Text = "학교 찾기", Left = 382, Top = 112, Width = 100, Height = 26 },
                L("인증키", 16, 148), tNeis = SecretBox(110, 148, 220),
                lNeisState = new Label { Text = StateText(cfg.NeisKey), Left = 338, Top = 151, AutoSize = true, ForeColor = SystemColors.GrayText },
                bNeisClear = new Button { Text = "지우기", Left = 424, Top = 146, Width = 58, Height = 26 },
                new Label { Text = "새 키를 입력하면 교체, 비워 두면 그대로 유지", Left = 110, Top = 178, AutoSize = true, ForeColor = SystemColors.GrayText },
                Link("인증키 발급", "https://open.neis.go.kr/portal/guide/actKeyPage.do", 16, 178) });

            var gW = new GroupBox { Text = "날씨 (시계 위)", Left = 12, Top = 234, Width = 496, Height = 220 };
            gW.Controls.AddRange(new Control[] {
                cWeather = C("날씨 표시", cfg.ShowWeather, 16, 24),
                rMeteo = new RadioButton { Text = "Open-Meteo (인증키 필요 없음)", Left = 32, Top = 52, AutoSize = true, Checked = cfg.WeatherSource == 0 },
                rKma = new RadioButton { Text = "기상청 단기예보 (공공데이터포털 인증키 필요)", Left = 32, Top = 78, AutoSize = true, Checked = cfg.WeatherSource == 1 },
                L("기상청 인증키", 32, 110), tKma = SecretBox(130, 110, 200),
                lKmaState = new Label { Text = StateText(cfg.KmaKey), Left = 338, Top = 113, AutoSize = true, ForeColor = SystemColors.GrayText },
                bKmaClear = new Button { Text = "지우기", Left = 424, Top = 108, Width = 58, Height = 26 },
                Link("인증키 발급 (공공데이터포털: 기상청_단기예보 조회서비스)", "https://www.data.go.kr/data/15084084/openapi.do", 130, 138),
                L("위도", 32, 172), tLat = T(cfg.Lat, 70, 172, 90), L("경도", 176, 172), tLon = T(cfg.Lon, 214, 172, 100),
                new Label { Text = "기본값: 배정고등학교", Left = 330, Top = 175, AutoSize = true, ForeColor = SystemColors.GrayText } });

            // 배경: "사진 배경"을 고르면 필요한 항목만 한 줄씩 아래에 펼쳐진다 (한 장씩 넘기기가 아니면 맞춤·효과 줄은 숨김)
            var gBg = new GroupBox { Text = "배경", Left = 12, Top = 8, Width = 496, Height = 80 };
            Button bBrowse;
            var pPhoto = new Panel { Left = 0, Top = 72, Width = 494, Visible = false };
            gBg.Controls.AddRange(new Control[] {
                new RadioButton { Text = "검은 바탕 (플립시계만)", Left = 16, Top = 22, AutoSize = true, Checked = cfg.BgMode != 1 },
                rPhoto = new RadioButton { Text = "사진 배경", Left = 16, Top = 48, AutoSize = true, Checked = cfg.BgMode == 1 } });
            Func<Panel> newRow = () => { var r = new Panel { Left = 0, Width = 494, Height = 30 }; pPhoto.Controls.Add(r); return r; };
            var rows = new List<Panel>();
            Func<Panel> addRow = () => { var r = newRow(); rows.Add(r); return r; };

            var rowFolder = addRow();
            rowFolder.Controls.AddRange(new Control[] { L("사진 폴더", 34, 8), tDir = T(cfg.PhotoDir, 110, 4, 290),
                bBrowse = new Button { Text = "찾아보기", Left = 406, Top = 2, Width = 76, Height = 26 } });
            var rowSub = addRow();
            cPhotoSec = Combo(380, 4, 102, PhotoSecNames, Array.IndexOf(PhotoSecChoices, cfg.PhotoSec), 1);
            rowSub.Controls.AddRange(new Control[] { cSub = C("하위 폴더 포함", cfg.PhotoSub, 110, 6), L("바뀌는 간격", 290, 8), cPhotoSec });
            var rowStyle = addRow();
            cStyle = Combo(110, 4, 200, new[] { "한 장씩 넘기기", "콜라주 (겹쳐 쌓기)", "플립 타일 (바둑판)" }, cfg.PhotoStyle, 0);
            rowStyle.Controls.AddRange(new Control[] { L("보여 주기", 34, 8), cStyle });
            var rowFit = addRow();                                            // 한 장씩 넘기기일 때만 보임
            cFit = Combo(110, 4, 140, new[] { "화면 채우기", "사진 전체 보이기", "자동 (권장)" }, cfg.PhotoFit, 2);
            cFx = Combo(370, 4, 112, new[] { "겹치기", "밀기", "천천히 확대" }, cfg.PhotoFx, 0);
            rowFit.Controls.AddRange(new Control[] { L("맞춤", 34, 8), cFit, L("효과", 320, 8), cFx });
            var rowClock = addRow();
            cPos = Combo(110, 4, 140, new[] { "오른쪽 아래", "왼쪽 아래", "10분마다 번갈아" }, cfg.PanelPos, 2);
            cPSize = Combo(370, 4, 112, new[] { "아주 작게", "작게", "보통", "크게" }, Math.Max(0, Array.IndexOf(PanelSizeVals, cfg.PanelSize)), 2);
            rowClock.Controls.AddRange(new Control[] { L("시계 판", 34, 8), cPos, L("크기", 320, 8), cPSize });
            var rowInfo = addRow();
            rowInfo.Controls.AddRange(new Control[] { L("판에 보일 정보", 34, 8),
                cPhDate = C("날짜", cfg.PhotoShowDate, 140, 6), cPhWeather = C("날씨", cfg.PhotoShowWeather, 215, 6),
                cPhSched = C("일정", cfg.PhotoShowSched, 290, 6), cPhMeal = C("급식", cfg.PhotoShowMeal, 365, 6) });

            // 모니터가 둘 이상이면 모니터별 역할도 같은 곳에서 고른다
            var screens = Screen.AllScreens;
            Panel rowMon = null;
            if (screens.Length >= 2)
            {
                rowMon = new Panel { Left = 0, Width = 494, Height = 34 + screens.Length * 28 };
                pPhoto.Controls.Add(rowMon);
                rowMon.Controls.Add(new Label { Text = "모니터별 화면", Left = 34, Top = 8, AutoSize = true, Font = new Font(Font, FontStyle.Bold) });
                var bId = new Button { Text = "번호 확인", Left = 380, Top = 2, Width = 102, Height = 26 };
                bId.Click += (s, e) => ShowMonitorNumbers();
                rowMon.Controls.Add(bId);
                var saved = Settings.ParseRoles(cfg.MonitorRoles);
                for (int mi = 0; mi < screens.Length; mi++)
                {
                    var sc = screens[mi];
                    var mm = System.Text.RegularExpressions.Regex.Match(sc.DeviceName ?? "", @"DISPLAY(\d+)");
                    string num = mm.Success ? mm.Groups[1].Value : (mi + 1).ToString();
                    string shape = sc.Bounds.Height > sc.Bounds.Width ? "세로" : "가로";
                    int role = 0;
                    foreach (var kv in saved) if (string.Equals(kv.Key, sc.DeviceName, StringComparison.OrdinalIgnoreCase)) role = kv.Value;
                    int my = 32 + mi * 28;
                    var cb = Combo(250, my, 232, new[] { "시계와 사진", "시계만 (검은 바탕)", "사진만 (시계 없음)", "검은 화면" }, role, 0);
                    monCombos.Add(cb); monDevices.Add(sc.DeviceName);
                    rowMon.Controls.Add(new Label { Text = num + "번 · " + sc.Bounds.Width + "×" + sc.Bounds.Height + " " + shape + (sc.Primary ? " (주)" : ""), Left = 50, Top = my + 3, Width = 196, Height = 22 });
                    rowMon.Controls.Add(cb);
                }
                rows.Add(rowMon);
            }
            gBg.Controls.Add(pPhoto);
            // 보이는 줄만 위에서부터 차례로 쌓아 높이를 맞춤
            Action relayout = () =>
            {
                int y = 4;
                foreach (var r in rows)
                {
                    bool show = r != rowFit || cStyle.SelectedIndex == 0;
                    r.Visible = show;
                    if (show) { r.Top = y; y += r.Height + 2; }
                }
                pPhoto.Height = y + 2;
                pPhoto.Visible = rPhoto.Checked;
                gBg.Height = rPhoto.Checked ? pPhoto.Top + pPhoto.Height + 6 : 80;
            };
            bBrowse.Click += (s, e) =>
            {
                using (var fb = new FolderBrowserDialog { Description = "화면보호기 배경으로 쓸 사진 폴더를 고르세요.", ShowNewFolderButton = false })
                {
                    if (System.IO.Directory.Exists(tDir.Text)) fb.SelectedPath = tDir.Text;
                    if (fb.ShowDialog(this) == DialogResult.OK) { tDir.Text = fb.SelectedPath; rPhoto.Checked = true; }
                }
            };

            var test = new Button { Text = "지금 가져와 보기", Left = 16, Top = 28, Width = 150, Height = 34 };
            var ok = new Button { Text = "확인", Left = 358, Top = 550, Width = 85, Height = 34 };
            var cancel = new Button { Text = "취소", Left = 451, Top = 550, Width = 85, Height = 34, DialogResult = DialogResult.Cancel };
            var hint = new Label { Text = "선택한 정보를 지금 받아 보고 결과를 보여 줍니다.", Left = 176, Top = 37, AutoSize = true, ForeColor = SystemColors.GrayText };

            bFind.Click += (s, e) =>
            {
                string key = tNeis.Text.Trim().Length > 0 ? tNeis.Text.Trim() : (clearNeis ? "" : cfg.NeisKey);
                string guess = tL.Text.Trim();
                using (var f = new SchoolSearchForm(key, guess == "배정고등학교" ? "" : guess))
                {
                    if (f.ShowDialog(this) != DialogResult.OK || f.Picked == null) return;
                    var hit = f.Picked;
                    tAtpt.Text = hit.AtptCode;
                    tSchool.Text = hit.Code;
                    string oldName = tL.Text.Trim();
                    if (oldName.Length == 0 || oldName == "배정고등학교") tL.Text = hit.Name;
                    // 주소의 시·군·구로 날씨 위치(위도·경도)도 채움 (인터넷 없이 프로그램 안의 표에서 찾음)
                    double la, lo; string where;
                    string msg = hit.Name + "(" + hit.AtptName + ")로 설정했습니다.\n\n";
                    if (Geo.TryLocate(hit.Address, out la, out lo, out where))
                    {
                        tLat.Text = la.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture);
                        tLon.Text = lo.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture);
                        msg += "날씨 위치도 " + where + " 중심으로 바꿨습니다 (위도 " + tLat.Text + ", 경도 " + tLon.Text + ").\n" +
                               "기상청 날씨는 5km 단위라 이 정도면 충분합니다. 더 정확히 하려면 위도·경도를 직접 고쳐도 됩니다.";
                    }
                    else
                        msg += "주소로 날씨 위치를 찾지 못했습니다. 위도·경도를 우리 학교 위치로 바꿔 주세요.\n" +
                               "주소: " + hit.Address + "\n(구글 지도에서 학교를 오른쪽 클릭하면 위도, 경도가 나옵니다.)";
                    MessageBox.Show(this, msg, "학교 찾기", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };
            bNeisClear.Click += (s, e) => { clearNeis = true; tNeis.Text = ""; lNeisState.Text = "지움 (확인을 누르면 삭제)"; };
            bKmaClear.Click += (s, e) => { clearKma = true; tKma.Text = ""; lKmaState.Text = "지움 (확인을 누르면 삭제)"; };
            tNeis.TextChanged += (s, e) => { if (tNeis.Text.Length > 0) { clearNeis = false; lNeisState.Text = "새 키로 교체"; } };
            tKma.TextChanged += (s, e) => { if (tKma.Text.Length > 0) { clearKma = false; lKmaState.Text = "새 키로 교체"; } };

            // 쓰이지 않는 세부 항목은 흐리게 두지 않고 아예 감춘다 (인증키 칸만 흐리게 남겨 위치를 알 수 있게 함)
            var origTop = new Dictionary<Control, int>();
            foreach (var gg in new[] { gClock, gSchool, gW }) foreach (Control cc in gg.Controls) origTop[cc] = cc.Top;
            Action reflow = () =>
            {
                bool photo = rPhoto.Checked;                                   // 사진 배경에서는 화면 크기를 쓰지 않음
                foreach (Control c in gClock.Controls) if (origTop[c] >= 50) c.Visible = !photo;
                gClock.Height = photo ? 62 : 94;
                gCorner.Top = gClock.Bottom + 8; gPerf.Top = gCorner.Bottom + 8; gAl.Top = gPerf.Bottom + 8;
                bool sc = cSched.Checked;                                      // 일정을 끄면 넘김 간격·속도 줄을 감춤
                foreach (Control c in gSchool.Controls)
                {
                    int t = origTop[c];
                    if (t >= 75 && t < 100) c.Visible = sc;
                    if (t >= 100) c.Top = t - (sc ? 0 : 34);
                }
                gSchool.Height = sc ? 218 : 184;
                bool wOn = cWeather.Checked;                                   // 날씨를 끄면 서버·위치 줄을 감추고 인증키 줄만 남김
                foreach (Control c in gW.Controls)
                {
                    int t = origTop[c];
                    c.Visible = wOn || !((t >= 40 && t < 100) || t >= 160);
                    if (t >= 100 && t < 160) c.Top = t - (wOn ? 0 : 58);
                }
                gW.Height = wOn ? 220 : 110;
                gW.Top = gSchool.Bottom + 8;
            };
            EventHandler sync = (s, e) =>
            {
                tNeis.Enabled = bNeisClear.Enabled = tAtpt.Enabled = tSchool.Enabled = bFind.Enabled = cSched.Checked || cMeal.Checked;
                cRot.Enabled = cSpeed.Enabled = cSched.Checked;
                rMeteo.Enabled = rKma.Enabled = tLat.Enabled = tLon.Enabled = cWeather.Checked;
                tKma.Enabled = bKmaClear.Enabled = cWeather.Checked && rKma.Checked;
                tDir.Enabled = bBrowse.Enabled = cSub.Enabled = cPhotoSec.Enabled = cPos.Enabled = cPSize.Enabled = rPhoto.Checked;
                relayout();
                reflow();
                foreach (var mc in monCombos) mc.Enabled = rPhoto.Checked;
                cStyle.Enabled = cPhDate.Enabled = cPhWeather.Enabled = cPhSched.Enabled = cPhMeal.Enabled = rPhoto.Checked;
                cFit.Enabled = cFx.Enabled = rPhoto.Checked && cStyle.SelectedIndex == 0;       // 맞춤·효과는 한 장씩 넘기기에서만
            };
            rPhoto.CheckedChanged += sync;
            sync += (s, e) => { cDisp.Enabled = !rPhoto.Checked; };
            sync(null, null);
            foreach (var cb in new[] { cSched, cMeal, cWeather }) cb.CheckedChanged += sync;
            rKma.CheckedChanged += sync;
            cStyle.SelectedIndexChanged += sync;
            sync(null, null);

            test.Click += (s, e) =>
            {
                var tmp = Collect(Settings.Load());     // 저장된 인증키를 그대로 쓰되, 새로 입력한 키가 있으면 그것으로 시험
                Cursor = Cursors.WaitCursor;
                string r;
                try { InfoService.LoadCache(); r = InfoService.Refresh(tmp, true); }
                catch (Exception ex) { r = "오류: " + ex.Message; }
                finally { Cursor = Cursors.Default; }
                MessageBox.Show(this, r, "가져오기 결과", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            ok.Click += (s, e) => { Collect(cfg).Save(); DialogResult = DialogResult.OK; Close(); };

            
            // ── 업데이트: 버튼 한 번으로 GitHub 의 새 버전을 받아 설치 ──
            TabPage pg4 = null;
            var upd = new Button { Text = "업데이트 확인", Left = 16, Top = 54, Width = 130, Height = 34 };
            var updInfo = new Label { Left = 156, Top = 56, Width = 330, Height = 32, ForeColor = SystemColors.GrayText,
                                      Text = "버튼을 누르면 GitHub에서 새 버전을 확인합니다." };
            string foundVer = null; bool busy = false;
            Action<string> say = t => { if (!IsDisposed) BeginInvoke(new Action(() => { updInfo.Text = t; })); };
            upd.Click += (s, e) =>
            {
                if (busy) return;
                busy = true; upd.Enabled = false;
                if (foundVer == null)
                {
                    updInfo.Text = "확인하는 중…";
                    new System.Threading.Thread(() =>
                    {
                        string err; string v = Updater.CheckLatest(out err);
                        if (IsDisposed) return;
                        BeginInvoke(new Action(() =>
                        {
                            busy = false; upd.Enabled = true;
                            if (v == null) updInfo.Text = "확인 실패: " + err;
                            else if (Updater.IsNewer(v, Settings.Version))
                            {
                                Updater.Remember(v);
                                foundVer = v; upd.Text = "지금 업데이트";
                                updInfo.Text = "새 버전 " + v + " 이(가) 있습니다.";
                                if (pg4 != null) pg4.Text = "업데이트 ●";
                            }
                            else { Updater.Remember(v); updInfo.Text = "최신 버전입니다."; }
                        }));
                    }) { IsBackground = true }.Start();
                }
                else
                {
                    string ver = foundVer;
                    new System.Threading.Thread(() =>
                    {
                        string err = Updater.DownloadAndStart(ver, say);
                        if (IsDisposed) return;
                        BeginInvoke(new Action(() =>
                        {
                            if (err == null) { updInfo.Text = "업데이트를 시작합니다."; Application.Exit(); return; }
                            busy = false; upd.Enabled = true; updInfo.Text = err;
                        }));
                    }) { IsBackground = true }.Start();
                }
            };

            // ── 탭: 화면 / 배경 / 정보 / 업데이트·정보 가져오기 ──
            Func<string, string> fmtAt = at =>
            {
                DateTime t;
                return at != null && DateTime.TryParseExact(at, "yyyyMMddHHmm", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out t) ? t.ToString("M월 d일 HH:mm") : "아직 없음";
            };
            var cur = InfoService.Current;
            var gUpd = new GroupBox { Text = "업데이트", Left = 12, Top = 8, Width = 496, Height = 126 };
            cNotice = C("새 버전이 있으면 알려 주기 (화면 모서리와 이 창에 표시, 하루 한 번 확인)", cfg.ShowUpdateNotice, 16, 94);
            gUpd.Controls.AddRange(new Control[] {
                new Label { Text = "설치된 버전: " + Settings.AppName + " " + Settings.Version, Left = 16, Top = 26, AutoSize = true, Font = new Font(Font, FontStyle.Bold) },
                upd, updInfo, cNotice });
            var gFetch = new GroupBox { Text = "정보 가져오기", Left = 12, Top = 142, Width = 496, Height = 130 };
            gFetch.Controls.AddRange(new Control[] {
                test, hint,
                new Label { Text = "날씨 마지막 갱신: " + fmtAt(cur == null ? null : cur.WeatherAt) + "  (30분마다 확인)", Left = 16, Top = 76, AutoSize = true, ForeColor = SystemColors.GrayText },
                new Label { Text = "일정·급식 마지막 갱신: " + fmtAt(cur == null ? null : cur.SchoolAt) + "  (3시간마다, 날짜가 바뀌면 다시)", Left = 16, Top = 98, AutoSize = true, ForeColor = SystemColors.GrayText } });
            var about = new Label { Text = "배정고등학교 교육연구부 · MIT License", Left = 16, Top = 288, AutoSize = true, ForeColor = SystemColors.GrayText };
            var aboutLink = Link("github.com/" + Updater.Repo, "https://github.com/" + Updater.Repo, 16, 310);

            var tabs = new TabControl { Left = 4, Top = 4, Width = 540, Height = 536 };
            var pg1 = new TabPage("화면"); pg1.Controls.AddRange(new Control[] { gClock, gCorner, gPerf, gAl });
            var pg2 = new TabPage("배경"); pg2.Controls.Add(gBg);
            var pg3 = new TabPage("학교·날씨 정보"); pg3.Controls.AddRange(new Control[] { gSchool, gW });
            pg4 = new TabPage("업데이트"); pg4.Controls.AddRange(new Control[] { gUpd, gFetch, about, aboutLink });
            var allPages = new List<TabPage> { pg1, pg2, pg3, pg4 };
            foreach (var pg in allPages) { pg.UseVisualStyleBackColor = true; pg.AutoScroll = true; tabs.TabPages.Add(pg); }
            Controls.AddRange(new Control[] { tabs, ok, cancel });
            AcceptButton = ok; CancelButton = cancel;

            // 설정 창을 열면 새 버전이 있는지 조용히 확인하고, 있으면 업데이트 탭에 표시
            if (Updater.PendingVersion != null && cNotice.Checked) { foundVer = Updater.PendingVersion; upd.Text = "지금 업데이트"; updInfo.Text = "새 버전 " + foundVer + " 이(가) 있습니다."; pg4.Text = "업데이트 ●"; }
            Shown += (s, e) =>
            {
                if (!cNotice.Checked) return;
                new System.Threading.Thread(() =>
                {
                    string err; string v = Updater.CheckLatest(out err);
                    if (v == null || IsDisposed) return;
                    Updater.Remember(v);
                    BeginInvoke(new Action(() =>
                    {
                        if (busy || !Updater.IsNewer(v, Settings.Version)) return;
                        foundVer = v; upd.Text = "지금 업데이트";
                        updInfo.Text = "새 버전 " + v + " 이(가) 있습니다.";
                        pg4.Text = "업데이트 ●";
                    }));
                }) { IsBackground = true }.Start();
            };
        }

        // 모니터마다 큰 번호를 3초 동안 띄워서 어느 모니터가 몇 번인지 알려 줌
        void ShowMonitorNumbers()
        {
            foreach (var sc in Screen.AllScreens)
            {
                var mm = System.Text.RegularExpressions.Regex.Match(sc.DeviceName ?? "", @"DISPLAY(\d+)");
                string num = mm.Success ? mm.Groups[1].Value : "?";
                var f = new Form
                {
                    FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, TopMost = true, ShowInTaskbar = false,
                    BackColor = Color.FromArgb(20, 22, 26), Size = new Size(320, 320)
                };
                f.Location = new Point(sc.Bounds.X + (sc.Bounds.Width - f.Width) / 2, sc.Bounds.Y + (sc.Bounds.Height - f.Height) / 2);
                f.Controls.Add(new Label { Text = num, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.FromArgb(232, 163, 61), Font = new Font("Malgun Gothic", 120f, FontStyle.Bold) });
                var t = new Timer { Interval = 3000 };
                t.Tick += (s, e) => { t.Stop(); t.Dispose(); f.Close(); };
                f.Show(this); t.Start();
            }
        }

        Settings Collect(Settings c)
        {
            c.H24 = c24.Checked; c.ShowSeconds = cSec.Checked; c.ShowDate = cDate.Checked;
            c.ShowUpdateNotice = cNotice.Checked;
            c.LightMode = cLight.SelectedIndex < 0 ? 0 : cLight.SelectedIndex;
            c.LightAuto = false;                  // 저장할 때마다 자동 판정을 처음부터 다시 함
            int alSel = c.AllergyLast;
            for (int ai = 0; ai < rAllergy.Length; ai++) if (rAllergy[ai].Checked) alSel = ai + 1;
            c.AllergyLast = alSel;
            c.AllergyMode = cAlOn.Checked ? alSel : 0;
            var mineList = new List<string>();
            for (int ai = 1; ai <= 19; ai++) if (cMine[ai].Checked) mineList.Add(ai.ToString());
            c.AllergyMine = string.Join(",", mineList.ToArray());
            c.LeftText = tL.Text.Trim(); c.RightText = tR.Text.Trim();
            c.ShowSchedule = cSched.Checked; c.ShowMeal = cMeal.Checked;
            c.RotateSec = RotChoices[Math.Max(0, cRot.SelectedIndex)];
            c.FlipSpeedMs = SpeedChoices[Math.Max(0, cSpeed.SelectedIndex)];
            if (tNeis.Text.Trim().Length > 0) c.NeisKey = tNeis.Text.Trim(); else if (clearNeis) c.NeisKey = "";
            c.AtptCode = tAtpt.Text.Trim(); c.SchoolCode = tSchool.Text.Trim();
            c.ShowWeather = cWeather.Checked; c.WeatherSource = rKma.Checked ? 1 : 0;
            if (tKma.Text.Trim().Length > 0) c.KmaKey = tKma.Text.Trim(); else if (clearKma) c.KmaKey = "";
            c.DisplaySize = Math.Max(0, cDisp.SelectedIndex);
            c.BgMode = rPhoto.Checked ? 1 : 0;
            c.PhotoShowDate = cPhDate.Checked; c.PhotoShowWeather = cPhWeather.Checked; c.PhotoShowSched = cPhSched.Checked; c.PhotoShowMeal = cPhMeal.Checked;
            c.PhotoDir = tDir.Text.Trim(); c.PhotoSub = cSub.Checked;
            c.PhotoSec = PhotoSecChoices[Math.Max(0, cPhotoSec.SelectedIndex)];
            c.PhotoFit = Math.Max(0, cFit.SelectedIndex); c.PanelPos = Math.Max(0, cPos.SelectedIndex); c.PanelSize = PanelSizeVals[Math.Max(0, cPSize.SelectedIndex)];
            if (monCombos.Count > 0)
            {
                var parts = new List<string>();
                foreach (var kv in Settings.ParseRoles(c.MonitorRoles))          // 지금 연결되지 않은 모니터의 설정도 보관
                    if (!monDevices.Contains(kv.Key)) parts.Add(kv.Key + "=" + kv.Value);
                for (int mi = 0; mi < monCombos.Count; mi++) parts.Add(monDevices[mi] + "=" + Math.Max(0, monCombos[mi].SelectedIndex));
                c.MonitorRoles = string.Join(";", parts.ToArray());
            }
            c.PhotoStyle = Math.Max(0, cStyle.SelectedIndex); c.PhotoFx = Math.Max(0, cFx.SelectedIndex);
            c.Lat = tLat.Text.Trim(); c.Lon = tLon.Text.Trim();
            return c;
        }
    }
}
