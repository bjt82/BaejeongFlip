// 그리기(2/4): 날씨·학사일정·급식 정보 띠, 알레르기 꾸밈 글자, 날씨 아이콘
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
    partial class ClockRenderer
    {
        // ───────── 추가 정보 (날씨 · 학사일정 · 급식) ─────────
        static readonly Color InfoText = Color.FromArgb(206, 205, 200);
        static readonly Color Rain = Color.FromArgb(111, 168, 220);
        static readonly Color CloudC = Color.FromArgb(178, 181, 188);
        const string DowShort = "일월화수목금토";

        class InfoView
        {
            public InfoData Weather;
            public string TempText, WeatherLine1, WeatherLine2;
            public string SchedChip, SchedLine1, SchedLine2;           // 1, 2 는 첫 항목 (있는지 확인용)
            public List<string> Sched1 = new List<string>(), Sched2 = new List<string>();   // 돌아가며 보여 줄 항목
            public string MealLabel;
            public List<string> MealMenu;                              // 첫 끼 (있는지 확인용)
            public List<string> MealLabels = new List<string>();       // 번갈아 보여 줄 끼니들 (점심 ↔ 저녁)
            public List<List<string>> MealMenus = new List<List<string>>();
            public List<string> MealNotes = new List<string>();        // 끼니마다 메뉴 아래 작은 한 줄 (알레르기 요약), 없으면 null
        }

        static DateTime Ymd(string s)
        {
            DateTime d;
            return DateTime.TryParseExact(s, "yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out d) ? d : DateTime.MinValue;
        }
        static string Md(DateTime d) { return d.Month + "/" + d.Day + "(" + DowShort[(int)d.DayOfWeek] + ")"; }
        // 기간 끝 날짜: 같은 달이면 일만 (예: 12/14(월)~17(목))
        static string MdEnd(DateTime s0, DateTime e0) { return s0.Month == e0.Month ? e0.Day + "(" + DowShort[(int)e0.DayOfWeek] + ")" : Md(e0); }

        const double DinnerOnlyHour = 13.0;       // 이 시각부터 자정까지는 오늘 석식만 표시

        InfoView BuildInfoView()
        {
            var v = new InfoView();
            var d = InfoService.Current;
            if (d == null) return v;
            DateTime today = shown.Date;

            if (OnWeather && d.HasWeather)
            {
                DateTime at;
                bool fresh = DateTime.TryParseExact(d.WeatherAt, "yyyyMMddHHmm", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out at) && (shown - at).TotalHours < 6;
                if (fresh)
                {
                    v.Weather = d;
                    v.TempText = Math.Round(d.Temp).ToString("0") + "°";
                    v.WeatherLine1 = d.Sky;
                    v.WeatherLine2 = "최저 " + Math.Round(d.TMin) + "° · 최고 " + Math.Round(d.TMax) + "°" + (d.Pop >= 0 ? " · 강수 " + d.Pop + "%" : "");
                }
            }

            if (OnSched && d.Events != null)
            {
                var todays = new List<SchoolEvent>();
                var ups = new List<SchoolEvent>();
                foreach (var e in d.Events)
                {
                    DateTime s0 = Ymd(e.Start), e0 = Ymd(e.End);
                    if (e0 < today) continue;
                    if (s0 <= today) todays.Add(e); else ups.Add(e);
                }
                // 같은 날 시작하는 일정은 하나로 합침 (예: 11/19 대수능 · 대학수학능력시험)
                var merged = new List<SchoolEvent>();
                foreach (var e in ups)
                {
                    var last = merged.Count > 0 ? merged[merged.Count - 1] : null;
                    if (last != null && last.Start == e.Start)
                        merged[merged.Count - 1] = new SchoolEvent { Name = last.Name + " · " + e.Name, Start = last.Start,
                            End = string.CompareOrdinal(e.End, last.End) > 0 ? e.End : last.End };
                    else merged.Add(e);
                }
                // 일정을 한 건씩 넘겨 보여 주므로 같은 날 일정도 따로 표시 (합치면 길어져서 잘림)
                // ups = merged;
                if (todays.Count > 0)
                {
                    v.SchedChip = "오늘";
                    foreach (var e in todays)                        // 오늘 일정이 여러 건이면 첫 줄도 돌아가며 표시
                        v.Sched1.Add(Ymd(e.End) > today ? e.Name + "  (~" + Md(Ymd(e.End)) + ")" : e.Name);
                }
                else if (ups.Count > 0)
                {
                    var f = ups[0]; ups.RemoveAt(0);
                    v.SchedChip = "D-" + (int)(Ymd(f.Start) - today).TotalDays;
                    v.Sched1.Add(f.Name + "  " + Md(Ymd(f.Start)) + (f.End != f.Start ? "~" + MdEnd(Ymd(f.Start), Ymd(f.End)) : ""));
                }
                if (v.Sched1.Count > 0)                              // 둘째 줄: 다가오는 일정 (60일 이내, 최대 8건)
                    foreach (var e in ups)
                    {
                        int dd = (int)(Ymd(e.Start) - today).TotalDays;
                        if (dd > 60 || v.Sched2.Count >= 8) break;
                        v.Sched2.Add(Md(Ymd(e.Start)) + (e.End != e.Start ? "~" + MdEnd(Ymd(e.Start), Ymd(e.End)) : "") + "  " + e.Name + "  D-" + dd);
                    }
                if (v.Sched1.Count > 0) v.SchedLine1 = v.Sched1[0];
                if (v.Sched2.Count > 0) v.SchedLine2 = v.Sched2[0];
            }

            if (OnMeal && d.Meals != null && d.Meals.Count > 0)
            {
                // 시간대별 급식 표시 (항상 오늘 기준)
                //  - 13시 전: 오늘 중식·석식을 번갈아 (없는 끼니는 "오늘 중식 없음" 처럼 표시)
                //  - 13시부터 자정까지: 오늘 석식만 (없으면 "오늘 석식 없음"), 날짜가 바뀌면 다시 중식·석식
                //  - 오늘 급식이 아예 없으면(주말·휴일): "오늘 급식 없음"
                string todayS = today.ToString("yyyyMMdd");
                double hour = shown.Hour + shown.Minute / 60.0;
                MealDay lunch = d.Meals.Find(m => m.Date == todayS && m.Kind == "중식");
                MealDay dinner = d.Meals.Find(m => m.Date == todayS && m.Kind == "석식");
                Action<string, MealDay> add = (kind, m) =>
                {
                    v.MealLabels.Add("오늘 " + kind);
                    if (m != null && m.Menu != null && m.Menu.Count > 0)
                    {
                        string note;
                        v.MealMenus.Add(DecorateMenu(m, out note));
                        v.MealNotes.Add(note);
                    }
                    else { v.MealMenus.Add(new List<string> { "없음" }); v.MealNotes.Add(null); }
                };
                if (lunch == null && dinner == null)
                {
                    v.MealLabels.Add("오늘 급식"); v.MealMenus.Add(new List<string> { "없음" }); v.MealNotes.Add(null);
                }
                else
                {
                    if (hour < DinnerOnlyHour) add("중식", lunch);
                    add("석식", dinner);
                }
                v.MealLabel = v.MealLabels[0]; v.MealMenu = v.MealMenus[0];
            }
            return v;
        }

        // ── 꾸밈 글자: 글 안에 표시 문자를 넣어 일부만 작게·다른 색으로 그린다 (급식 알레르기 표시용) ──
        //  \u0001 작은 글씨(주황)  \u0002 작은 글씨(경고색)  \u0003 위첨자(주황)  \u0004 위첨자(경고색)  \u0005 끝
        const float SubScale = 0.72f;
        static readonly Color WarnColor = Color.FromArgb(255, 112, 88);

        struct Seg { public string T; public int Style; }

        static bool HasMarks(string t)
        {
            if (t == null) return false;
            for (int i = 0; i < t.Length; i++) if (t[i] >= '\u0001' && t[i] <= '\u0005') return true;
            return false;
        }

        static string StripMarks(string t)
        {
            if (!HasMarks(t)) return t;
            var sb = new System.Text.StringBuilder();
            foreach (char ch in t) if (ch < '\u0001' || ch > '\u0005') sb.Append(ch);
            return sb.ToString();
        }

        static List<Seg> Segs(string t)
        {
            var res = new List<Seg>(); var sb = new System.Text.StringBuilder(); int style = 0;
            Action flush = () => { if (sb.Length > 0) { res.Add(new Seg { T = sb.ToString(), Style = style }); sb.Length = 0; } };
            foreach (char ch in t)
            {
                if (ch >= '\u0001' && ch <= '\u0004') { flush(); style = ch; }
                else if (ch == '\u0005') { flush(); style = 0; }
                else sb.Append(ch);
            }
            flush();
            return res;
        }

        static string Mark(int style, string text) { return (char)style + text + '\u0005'; }

        // 급식 메뉴 한 끼를 알레르기 설정에 맞게 꾸민다. note: 메뉴 아래 작은 요약 줄(없으면 null)
        List<string> DecorateMenu(MealDay m, out string note)
        {
            note = null;
            int mode = Cfg.AllergyMode;
            var mine = new HashSet<int>();
            foreach (var part in (Cfg.AllergyMine ?? "").Split(','))
            {
                int n; if (int.TryParse(part.Trim(), out n) && n >= 1 && n <= 19) mine.Add(n);
            }
            var res = new List<string>();
            var all = new SortedDictionary<int, bool>();
            for (int i = 0; i < m.Menu.Count; i++)
            {
                string name = m.Menu[i];
                var codes = new List<int>();
                if (mode != 0 && m.Allergy != null && i < m.Allergy.Count && !string.IsNullOrEmpty(m.Allergy[i]))
                    foreach (var c in m.Allergy[i].Split('.')) { int n; if (int.TryParse(c, out n) && n >= 1 && n <= 19) codes.Add(n); }
                foreach (var c in codes) all[c] = true;
                string dec = name;
                if (codes.Count > 0)
                {
                    if (mode == 1)
                    {
                        for (int k = 0; k < codes.Count; k++)
                        {
                            dec += Mark(mine.Contains(codes[k]) ? 4 : 3, codes[k].ToString());
                            if (k < codes.Count - 1) dec += Mark(3, ",");
                        }
                    }
                    else if (mode == 2)
                    {
                        dec += Mark(1, "(");
                        for (int k = 0; k < codes.Count; k++)
                        {
                            dec += Mark(mine.Contains(codes[k]) ? 2 : 1, Settings.AllergyNames[codes[k]]);
                            if (k < codes.Count - 1) dec += Mark(1, "·");
                        }
                        dec += Mark(1, ")");
                    }
                    else if (mode == 4)
                    {
                        var hit = codes.FindAll(c => mine.Contains(c));
                        if (hit.Count > 0)
                            dec += Mark(2, "(" + string.Join("·", hit.ConvertAll(c => Settings.AllergyNames[c]).ToArray()) + ")");
                    }
                }
                res.Add(dec);
            }
            if (mode == 3 && all.Count > 0)
            {
                var sb = new System.Text.StringBuilder(Mark(1, "알레르기 유발:"));
                int k = 0;
                foreach (var kv in all)
                {
                    sb.Append(Mark(mine.Contains(kv.Key) ? 2 : 1, Settings.AllergyNames[kv.Key]));
                    if (++k < all.Count) sb.Append(Mark(1, "·"));
                }
                note = sb.ToString();
            }
            return res;
        }

        // 꾸밈 글자 조각들의 가로 간격 (본문 글자 뒤에 처음 붙는 작은 글씨만 살짝 띄움)
        static float SegGap(int prevStyle, int style, float size)
        {
            if (style == 0) return 0f;
            if (prevStyle == 0) return size * (style <= 2 ? 0.14f : 0.06f);   // 본문 글자 바로 뒤
            return size * (style <= 2 ? 0.08f : 0.05f);                          // 작은 글씨끼리 (글자 둘레의 빈칸은 폭에 잡히지 않아 따로 띄움)
        }

        // 글자 조각의 앞뒤 빈칸은 글자 폭에 잡히지 않으므로, 빈칸 수만큼 따로 띄운다
        static float SpaceW(string t, bool lead, float size)
        {
            int n = 0;
            if (lead) { while (n < t.Length && t[n] == ' ') n++; }
            else { while (n < t.Length && t[t.Length - 1 - n] == ' ') n++; }
            return n * size * 0.30f;
        }

        float Measure(string kind, string text, float size)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            if (!HasMarks(text)) return TextPath(kind, text, size).GetBounds().Width;
            float w = 0; int prev = 0;
            foreach (var sg in Segs(text))
            {
                string t = sg.T.Trim();
                w += SegGap(prev, sg.Style, size) + SpaceW(sg.T, true, size) + SpaceW(sg.T, false, size);
                if (t.Length > 0) w += TextPath(kind, t, sg.Style == 0 ? size : size * SubScale).GetBounds().Width;
                prev = sg.Style;
            }
            return w;
        }

        string Fit(string kind, string text, float size, float maxW)
        {
            if (string.IsNullOrEmpty(text) || Measure(kind, text, size) <= maxW) return text;
            text = StripMarks(text);                                  // 줄여야 할 때는 꾸밈 없이 자른다
            int lo = 0, hi = text.Length;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (Measure(kind, text.Substring(0, mid).TrimEnd() + "…", size) <= maxW) lo = mid; else hi = mid - 1;
            }
            return lo == 0 ? "" : text.Substring(0, lo).TrimEnd() + "…";
        }

        float DrawText(Graphics g, string kind, string text, float size, Color c, float x, float yc)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            if (HasMarks(text))
            {
                float cx0 = x; int prev = 0;
                foreach (var sg in Segs(text))
                {
                    cx0 += SegGap(prev, sg.Style, size) + SpaceW(sg.T, true, size);
                    string tt = sg.T.Trim();
                    if (tt.Length == 0) { cx0 += SpaceW(sg.T, false, size); prev = sg.Style; continue; }
                    float ss = sg.Style == 0 ? size : size * SubScale;
                    var sp = TextPath(kind, tt, ss);
                    float sw = sp.GetBounds().Width;
                    Color sc = sg.Style == 0 ? c : Color.FromArgb(c.A, (sg.Style == 2 || sg.Style == 4) ? WarnColor : Accent);
                    float dy = sg.Style >= 3 ? -size * 0.30f : (sg.Style > 0 ? size * 0.03f : 0f);
                    var st0 = g.Save();
                    g.TranslateTransform(cx0 + sw / 2f, yc + dy);
                    using (var b = new SolidBrush(sc)) g.FillPath(b, sp);
                    g.Restore(st0);
                    cx0 += sw + SpaceW(sg.T, false, size); prev = sg.Style;
                }
                return cx0 - x;
            }
            var p = TextPath(kind, text, size);
            float bw = p.GetBounds().Width;
            var st = g.Save();
            g.TranslateTransform(x + bw / 2f, yc);
            using (var b = new SolidBrush(c)) g.FillPath(b, p);
            g.Restore(st);
            return bw;
        }

        float ChipWidth(string text, float s) { return Measure("infob", text, s * 0.86f) + s * 1.1f; }

        float DrawChip(Graphics g, string text, float s, float x, float yc)
        {
            float cw = ChipWidth(text, s), ch = s * 1.85f;
            using (var rr = Rounded(new RectangleF(x, yc - ch / 2f, cw, ch), ch * 0.3f))
            using (var b = new SolidBrush(Color.FromArgb(46, Accent)))
                g.FillPath(b, rr);
            DrawText(g, "infob", text, s * 0.86f, Accent, x + s * 0.55f, yc);
            return cw;
        }

        // ── 일정 넘기기 (시계 카드처럼 위아래로) ──
        public long RotOffsetMs;            // 테스트용
        bool rotating;
        int RotFlipMs { get { return Math.Max(150, Math.Min(3000, Cfg.FlipSpeedMs)); } }

        long RotInterval { get { return Math.Max(3, Cfg.RotateSec) * 1000L; } }

        // 지금 보여 줄 항목, 직전 항목, 넘김 진행도(0~1, 1이면 끝)
        void RotState(long now, int count, long offset, out int idx, out int prev, out float t)
        {
            RotState(now, count, offset, RotInterval, out idx, out prev, out t);
        }

        void RotState(long now, int count, long offset, long iv, out int idx, out int prev, out float t)
        {
            long e = now + RotOffsetMs + offset;
            if (e < 0) e = 0;
            long slot = e / iv;
            idx = (int)(slot % count);
            prev = (int)((slot + count - 1) % count);
            t = slot == 0 ? 1f : Math.Min(1f, (e % iv) / (float)RotFlipMs);
        }

        // 급식은 메뉴를 읽을 시간이 필요해서 최소 10초 간격, 일정과 겹치지 않게 1/4 박자 어긋나게
        long MealInterval { get { return Math.Max(10000L, RotInterval); } }
        bool mealRotating;

        bool RotFlipping(long now)
        {
            if (mealRotating && (now + RotOffsetMs + MealInterval / 4) % MealInterval < RotFlipMs + 50) return true;
            if (!rotating) return false;
            long iv = RotInterval;
            long a = (now + RotOffsetMs) % iv, b = (now + RotOffsetMs + iv / 2) % iv;
            return a < RotFlipMs + 50 || b < RotFlipMs + 50;
        }

        // 한 줄 글자를 가운데 가로축 기준으로 접었다 펴기: 앞 절반은 이전 글자가 접히고, 뒤 절반은 새 글자가 펴짐
        void DrawFlipText(Graphics g, string kind, string oldT, string newT, float size, Color c, float x, float yc, float t)
        {
            if (t >= 1f || oldT == newT) { DrawText(g, kind, newT, size, c, x, yc); return; }
            string txt = t < 0.5f ? oldT : newT;
            float sY = (float)Math.Abs(Math.Cos(t * Math.PI));
            if (sY < 0.03f) return;
            var st = g.Save();
            g.TranslateTransform(0, yc);
            g.ScaleTransform(1, sY);
            g.TranslateTransform(0, -yc);
            DrawText(g, kind, txt, size, Color.FromArgb((int)(c.A * (0.3f + 0.7f * sY)), c), x, yc);
            g.Restore(st);
        }

        // ── 날씨 ↔ 일정 자리 바꾸기 (번인 방지): 10분마다, 모서리 문구와 5분 어긋나게 ──
        public const int SwapMs = 10 * 60 * 1000;
        public long SwapOffsetMs;            // 테스트용
        int SwapFlipMs { get { return Math.Max(400, RotFlipMs + 200); } }
        bool swapping;

        void SwapState(long now, out bool swapped, out bool prevSwapped, out float t)
        {
            long e = now + SwapOffsetMs + SwapMs / 2;     // 처음 5분은 날씨 왼쪽, 그 뒤 10분마다 교대
            long slot = e / SwapMs;
            swapped = slot % 2 == 0;
            swapped = !swapped;                           // slot 0 → 날씨 왼쪽
            prevSwapped = !swapped;
            t = slot == 0 ? 1f : Math.Min(1f, (e % SwapMs) / (float)SwapFlipMs);
        }

        // 시계 판 안의 날씨 ↔ 일정 교대 간격 (일정 넘김 간격의 2배, 최소 12초)
        long PanelAltInterval { get { return Math.Max(12000L, RotInterval * 2); } }
        bool panelAlt;

        bool PanelAltFlipping(long now)
        {
            if (!panelAlt) return false;
            long iv = PanelAltInterval;
            return (now + RotOffsetMs + iv / 3) % iv < SwapFlipMs + 50;
        }

        bool SwapFlipping(long now)
        {
            if (!swapping) return false;
            long e = now + SwapOffsetMs + SwapMs / 2;
            return e / SwapMs > 0 && e % SwapMs < SwapFlipMs + 50;
        }

        void DrawTopBand(Graphics g, InfoView v, float cx, float cy, float dh, float maxTotal, long now)
        {
            bool both = v.Weather != null && v.SchedLine1 != null;
            if (both && driftScale == 0f)
            {
                // 작은 시계 판 안: 폭이 좁아서 날씨와 일정을 한 자리에서 번갈아 넘김
                panelAlt = true;
                long iv = PanelAltInterval, e = now + RotOffsetMs + iv / 3;
                long slot = e / iv;
                int cur = slot % 2 == 0 ? 1 : 2, prev = cur == 1 ? 2 : 1;
                float pt = slot == 0 ? 1f : Math.Min(1f, (e % iv) / (float)SwapFlipMs);
                if (pt >= 1f) { DrawTopBandContent(g, v, cx, cy, dh, maxTotal, now, false, cur); return; }
                float pY = (float)Math.Abs(Math.Cos(pt * Math.PI));
                if (pY < 0.03f) return;
                var ps = g.Save();
                g.TranslateTransform(0, cy);
                g.ScaleTransform(1, pY);
                g.TranslateTransform(0, -cy);
                DrawTopBandContent(g, v, cx, cy, dh, maxTotal, now, false, pt < 0.5f ? prev : cur);
                g.Restore(ps);
                return;
            }
            swapping = both;
            bool sw = false, prevSw = false; float t = 1f;
            if (both) SwapState(now, out sw, out prevSw, out t);
            if (t >= 1f) { DrawTopBandContent(g, v, cx, cy, dh, maxTotal, now, sw); return; }
            // 시계 카드처럼 가운데 가로축 기준으로 접었다 펴기
            float sY = (float)Math.Abs(Math.Cos(t * Math.PI));
            if (sY < 0.03f) return;
            var st = g.Save();
            g.TranslateTransform(0, cy);
            g.ScaleTransform(1, sY);
            g.TranslateTransform(0, -cy);
            DrawTopBandContent(g, v, cx, cy, dh, maxTotal, now, t < 0.5f ? prevSw : sw);
            g.Restore(st);
        }

        void DrawTopBandContent(Graphics g, InfoView v, float cx, float cy, float dh, float maxTotal, long now, bool schedFirst, int only = 0)
        {
            float s1 = dh * 0.27f, s2 = dh * 0.21f, tempS = dh * 0.50f, iconS = dh * 0.82f;
            float y1 = cy - dh * 0.19f, y2 = cy + dh * 0.21f;

            bool showW = v.Weather != null && only != 2, showS = v.SchedLine1 != null && only != 1;
            float wW = 0, tempW = 0, wTextW = 0;
            if (showW)
            {
                tempW = Measure("temp", v.TempText, tempS);
                wTextW = Math.Max(Measure("infob", v.WeatherLine1, s1), Measure("info", v.WeatherLine2, s2));
                wW = iconS + dh * 0.16f + tempW + dh * 0.24f + wTextW;
            }
            float sW = 0, chipW = 0;
            if (showS)
            {
                chipW = ChipWidth(v.SchedChip, s1);
                float w1 = 0, w2 = 0;                               // 돌아가는 항목 중 가장 긴 것 기준 (넘길 때 폭이 흔들리지 않게)
                foreach (var t1 in v.Sched1) w1 = Math.Max(w1, Measure("infob", t1, s1));
                foreach (var t2 in v.Sched2) w2 = Math.Max(w2, Measure("info", t2, s2));
                sW = Math.Max(chipW + s1 * 0.6f + w1, w2);
            }
            float sep = (wW > 0 && sW > 0) ? dh * 0.9f : 0f;
            if (wW + sep + sW > maxTotal) sW = Math.Max(dh * 2f, maxTotal - wW - sep);
            float x0 = cx - (wW + sep + sW) / 2f;
            // 자리: 기본은 [날씨 | 일정], 바꾼 상태는 [일정 | 날씨]
            float xWeather = schedFirst ? x0 + sW + sep : x0;
            float xSep = schedFirst ? x0 + sW : x0 + wW;
            float xSched = schedFirst ? x0 : x0 + wW + sep;

            if (showW)
            {
                float x = xWeather;
                DrawWeatherIcon(g, v.Weather.Icon, x + iconS / 2f, cy, iconS);
                float tx = x + iconS + dh * 0.16f;
                DrawText(g, "temp", v.TempText, tempS, Digit, tx, cy);
                float lx = tx + tempW + dh * 0.24f;
                DrawText(g, "infob", v.WeatherLine1, s1, InfoText, lx, y1);
                DrawText(g, "info", v.WeatherLine2, s2, Muted, lx, y2);
            }
            if (sep > 0)
            {
                using (var pen = new Pen(Color.FromArgb(70, Muted), Math.Max(1f, dh * 0.015f)))
                    g.DrawLine(pen, xSep + sep / 2f, cy - dh * 0.36f, xSep + sep / 2f, cy + dh * 0.36f);
            }
            if (showS)
            {
                float x = xSched;
                float ly1 = v.SchedLine2 == null ? cy : y1;
                float cw = DrawChip(g, v.SchedChip, s1, x, ly1);
                float rest = sW - cw - s1 * 0.6f;
                int i1, p1, i2, p2; float t1f, t2f;
                RotState(now, v.Sched1.Count, 0, out i1, out p1, out t1f);
                DrawFlipText(g, "infob", Fit("infob", v.Sched1[p1], s1, rest), Fit("infob", v.Sched1[i1], s1, rest),
                             s1, InfoText, x + cw + s1 * 0.6f, ly1, v.Sched1.Count > 1 ? t1f : 1f);
                if (v.Sched2.Count > 0)
                {
                    // 둘째 줄은 반 박자 늦게 넘겨서 두 줄이 동시에 움직이지 않게 함
                    RotState(now, v.Sched2.Count, RotInterval / 2, out i2, out p2, out t2f);
                    DrawFlipText(g, "info", Fit("info", v.Sched2[p2], s2, sW), Fit("info", v.Sched2[i2], s2, sW),
                                 s2, Muted, x, y2, v.Sched2.Count > 1 ? t2f : 1f);
                }
                rotating = v.Sched1.Count > 1 || v.Sched2.Count > 1;
            }
        }

        int mealLinesForced;                  // 시계 중심 화면에서 정한 급식 줄 수 (0이면 자동)
        float mealLineK = 2.2f;               // 급식 줄 간격 (글자 크기의 배수)

        // 메뉴를 n줄로 고르게 나누기 (줄마다 폭이 비슷하도록)
        List<string>[] SplitMealN(List<string> menu, float s, int n)
        {
            if (n <= 1 || menu.Count < 2) return new[] { menu };
            n = Math.Min(n, menu.Count);
            string sepT = " · ";
            float total = Measure("info", string.Join(sepT, menu.ToArray()), s);
            float target = total / n;
            var res = new List<List<string>>();
            var curLine = new List<string>();
            for (int i = 0; i < menu.Count; i++)
            {
                var trial = new List<string>(curLine) { menu[i] };
                int left = menu.Count - i;                     // 남은 메뉴 수
                int linesLeft = n - res.Count;                 // 남은 줄 수 (지금 줄 포함)
                bool mustBreak = curLine.Count > 0 && left < linesLeft;   // 남은 줄마다 하나씩은 있어야 함
                if (curLine.Count > 0 && res.Count < n - 1 &&
                    (mustBreak || Measure("info", string.Join(sepT, trial.ToArray()), s) > target * 1.08f))
                {
                    res.Add(curLine);
                    curLine = new List<string> { menu[i] };
                }
                else curLine = trial;
            }
            if (curLine.Count > 0) res.Add(curLine);
            return res.ToArray();
        }

        // 급식 띠를 lines 줄로 그릴 때의 폭 (점심·저녁 중 넓은 쪽)
        float MealWidth(InfoView v, float dh, int lines)
        {
            float s = dh * 0.27f, widest = 0, chipMax = 0;
            for (int k = 0; k < v.MealMenus.Count; k++) chipMax = Math.Max(chipMax, ChipWidth(v.MealLabels[k], s));
            for (int k = 0; k < v.MealMenus.Count; k++)
            {
                foreach (var line in SplitMealN(v.MealMenus[k], s, lines))
                    widest = Math.Max(widest, Measure("info", string.Join(" · ", line.ToArray()), s));
                if (k < v.MealNotes.Count && v.MealNotes[k] != null) widest = Math.Max(widest, Measure("info", v.MealNotes[k], s));
            }
            return chipMax + s * 0.7f + widest;
        }

        // 위 띠의 자연스러운 폭: 날씨 블록, 일정 블록 (잘림 없이)
        void TopBandWidths(InfoView v, float dh, out float wW, out float sW)
        {
            float s1 = dh * 0.27f, s2 = dh * 0.21f, tempS = dh * 0.50f, iconS = dh * 0.82f;
            wW = 0; sW = 0;
            if (v.Weather != null)
                wW = iconS + dh * 0.16f + Measure("temp", v.TempText, tempS) + dh * 0.24f +
                     Math.Max(Measure("infob", v.WeatherLine1, s1), Measure("info", v.WeatherLine2, s2));
            if (v.SchedLine1 != null)
            {
                float w1 = 0, w2 = 0;
                foreach (var t1 in v.Sched1) w1 = Math.Max(w1, Measure("infob", t1, s1));
                foreach (var t2 in v.Sched2) w2 = Math.Max(w2, Measure("info", t2, s2));
                sW = Math.Max(ChipWidth(v.SchedChip, s1) + s1 * 0.6f + w1, w2);
            }
        }

        // 급식 메뉴를 한 줄 또는 두 줄로 나누기
        List<string>[] SplitMeal(List<string> menu, float s, float maxW, float chipW)
        {
            if (mealLinesForced > 0) return SplitMealN(menu, s, mealLinesForced);
            string sepT = " · ";
            string all = string.Join(sepT, menu.ToArray());
            if (menu.Count < 2 || chipW + s * 0.7f + Measure("info", all, s) <= maxW) return new[] { menu };
            int best = 1; float bestDiff = float.MaxValue;
            for (int i = 1; i < menu.Count; i++)
            {
                float a = Measure("info", string.Join(sepT, menu.GetRange(0, i).ToArray()), s);
                float b = Measure("info", string.Join(sepT, menu.GetRange(i, menu.Count - i).ToArray()), s);
                float diff = Math.Abs(a - b);
                if (diff < bestDiff) { bestDiff = diff; best = i; }
            }
            return new[] { menu.GetRange(0, best), menu.GetRange(best, menu.Count - best) };
        }

        static bool HasNote(InfoView v, int k) { return k < v.MealNotes.Count && v.MealNotes[k] != null; }
        static bool AnyNote(InfoView v) { for (int k = 0; k < v.MealNotes.Count; k++) if (v.MealNotes[k] != null) return true; return false; }

        int MealLineCount(InfoView v, float dh, float W)
        {
            float s = dh * 0.27f;
            int n = 1;
            for (int i = 0; i < v.MealMenus.Count; i++)
                n = Math.Max(n, SplitMeal(v.MealMenus[i], s, W * 0.86f, ChipWidth(v.MealLabels[i], s)).Length + (HasNote(v, i) ? 1 : 0));
            return n;
        }

        void DrawMealBand(Graphics g, InfoView v, float cx, float top, float dh, float W, long now)
        {
            float s = dh * 0.27f, lineH = s * mealLineK, maxW = W * 0.86f, gap = s * 0.7f;
            string sepT = " · ";
            int n = v.MealMenus.Count;
            // 끼니마다 줄 나누기, 그리고 가장 넓은 것 기준으로 왼쪽 위치 고정 (넘길 때 옆으로 흔들리지 않게)
            var texts = new string[n][];
            float chipMax = 0, widest = 0;
            for (int k = 0; k < n; k++) chipMax = Math.Max(chipMax, ChipWidth(v.MealLabels[k], s));
            int maxLines = 1;
            for (int k = 0; k < n; k++)
            {
                var lines = SplitMeal(v.MealMenus[k], s, maxW, chipMax);
                texts[k] = new string[lines.Length];
                maxLines = Math.Max(maxLines, lines.Length + (HasNote(v, k) ? 1 : 0));
                for (int i = 0; i < lines.Length; i++)
                {
                    texts[k][i] = Fit("info", string.Join(sepT, lines[i].ToArray()), s, maxW - chipMax - gap);
                    widest = Math.Max(widest, Measure("info", texts[k][i], s));
                }
                if (HasNote(v, k)) widest = Math.Max(widest, Measure("info", Fit("info", v.MealNotes[k], s, maxW - chipMax - gap), s));
            }
            float x = cx - (chipMax + gap + widest) / 2f;
            float y = top + lineH / 2f;
            float bandMid = top + maxLines * lineH / 2f;

            int idx = 0, prev = 0; float t = 1f;
            mealRotating = n > 1;
            if (n > 1) RotState(now, n, MealInterval / 4, MealInterval, out idx, out prev, out t);
            int show = t < 0.5f ? prev : idx;
            float sY = t >= 1f ? 1f : (float)Math.Abs(Math.Cos(t * Math.PI));
            if (sY < 0.03f) return;
            var st = g.Save();
            if (sY < 0.999f)
            {
                g.TranslateTransform(0, bandMid);
                g.ScaleTransform(1, sY);
                g.TranslateTransform(0, -bandMid);
            }
            DrawChip(g, v.MealLabels[show], s, x, y);
            var col = Color.FromArgb((int)(255 * (0.3f + 0.7f * sY)), InfoText);
            for (int i = 0; i < texts[show].Length; i++)
                DrawText(g, "info", texts[show][i], s, col, x + chipMax + gap, y + i * lineH);
            if (HasNote(v, show))
                DrawText(g, "info", Fit("info", v.MealNotes[show], s, maxW - chipMax - gap), s, col, x + chipMax + gap, y + texts[show].Length * lineH);
            g.Restore(st);
        }

        void DrawCloud(Graphics g, float cx, float cy, float S, Color c)
        {
            // 도형을 하나씩 같은 색으로 칠해 겹친 부분에 구멍이 생기지 않게 함
            using (var b = new SolidBrush(c))
            {
                g.FillEllipse(b, cx - S * 0.36f, cy - S * 0.08f, S * 0.34f, S * 0.30f);
                g.FillEllipse(b, cx - S * 0.16f, cy - S * 0.26f, S * 0.42f, S * 0.42f);
                g.FillEllipse(b, cx + S * 0.08f, cy - S * 0.08f, S * 0.30f, S * 0.30f);
                using (var rr = Rounded(new RectangleF(cx - S * 0.36f, cy - S * 0.02f, S * 0.74f, S * 0.24f), S * 0.12f))
                    g.FillPath(b, rr);
            }
        }

        void DrawSun(Graphics g, float cx, float cy, float S)
        {
            float r = S * 0.19f;
            using (var b = new SolidBrush(Accent)) g.FillEllipse(b, cx - r, cy - r, 2 * r, 2 * r);
            using (var pen = new Pen(Accent, Math.Max(1.2f, S * 0.055f)))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4;
                    float c0 = (float)Math.Cos(a), s0 = (float)Math.Sin(a);
                    g.DrawLine(pen, cx + c0 * r * 1.45f, cy + s0 * r * 1.45f, cx + c0 * r * 2.05f, cy + s0 * r * 2.05f);
                }
            }
        }

        void DrawWeatherIcon(Graphics g, string icon, float cx, float cy, float S)
        {
            switch (icon)
            {
                case "sun": DrawSun(g, cx, cy, S); break;
                case "partly":
                    DrawSun(g, cx - S * 0.14f, cy - S * 0.14f, S * 0.8f);
                    DrawCloud(g, cx + S * 0.04f, cy + S * 0.08f, S * 0.95f, CloudC);
                    break;
                case "rain":
                case "snow":
                case "thunder":
                    DrawCloud(g, cx, cy - S * 0.1f, S, CloudC);
                    if (icon == "rain")
                        using (var pen = new Pen(Rain, Math.Max(1.2f, S * 0.05f)))
                        {
                            pen.StartCap = pen.EndCap = LineCap.Round;
                            for (int i = -1; i <= 1; i++)
                                g.DrawLine(pen, cx + i * S * 0.18f + S * 0.03f, cy + S * 0.2f, cx + i * S * 0.18f - S * 0.04f, cy + S * 0.38f);
                        }
                    else if (icon == "snow")
                        using (var b = new SolidBrush(Digit))
                            for (int i = -1; i <= 1; i++)
                            {
                                float r = S * 0.045f, yy0 = cy + S * (i == 0 ? 0.34f : 0.26f);
                                g.FillEllipse(b, cx + i * S * 0.18f - r, yy0 - r, 2 * r, 2 * r);
                            }
                    else
                        using (var b = new SolidBrush(Accent))
                            g.FillPolygon(b, new[] {
                                new PointF(cx + S * 0.03f, cy + S * 0.12f), new PointF(cx - S * 0.10f, cy + S * 0.30f),
                                new PointF(cx, cy + S * 0.30f), new PointF(cx - S * 0.06f, cy + S * 0.46f),
                                new PointF(cx + S * 0.12f, cy + S * 0.24f), new PointF(cx + S * 0.02f, cy + S * 0.24f) });
                    break;
                case "fog":
                    using (var pen = new Pen(CloudC, Math.Max(1.2f, S * 0.06f)))
                    {
                        pen.StartCap = pen.EndCap = LineCap.Round;
                        for (int i = -1; i <= 1; i++)
                            g.DrawLine(pen, cx - S * 0.32f + (i == 0 ? S * 0.08f : 0), cy + i * S * 0.16f, cx + S * 0.32f, cy + i * S * 0.16f);
                    }
                    break;
                default: DrawCloud(g, cx, cy, S, CloudC); break;
            }
        }
    }
}
