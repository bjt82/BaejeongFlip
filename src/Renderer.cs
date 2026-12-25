// 그리기(1/4): 플립 카드, 글꼴·글자 경로, 시계 카드, 번인 방지 이동, 모서리 문구 자리 바꾸기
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
    // ───────────────────────── 카드 하나 ─────────────────────────
    class FlipCard
    {
        public string Cur, Prev;
        public long Start = -100000;
        public const int FlipMs = 600;

        public bool Set(string v, long now)
        {
            if (v == Cur) return false;
            Prev = Cur ?? v;
            Cur = v;
            Start = (Cur == Prev) ? -100000 : now;
            return true;
        }
        public double Progress(long now) { return Math.Min(1.0, (now - Start) / (double)FlipMs); }
        public bool Animating(long now) { return Progress(now) < 1.0; }
    }

    // ───────────────────────── 그리기 (WinForms와 분리) ─────────────────────────
    partial class ClockRenderer : IDisposable
    {
        static readonly Color Bg = Color.FromArgb(11, 12, 14);
        static readonly Color CardTop = Color.FromArgb(35, 36, 40);
        static readonly Color CardBot = Color.FromArgb(27, 28, 31);
        static readonly Color Digit = Color.FromArgb(236, 235, 230);
        static readonly Color Muted = Color.FromArgb(125, 127, 134);
        static readonly Color Seam = Color.FromArgb(5, 5, 6);
        static readonly Color Accent = Color.FromArgb(232, 163, 61);
        static readonly string[] Days = { "일요일", "월요일", "화요일", "수요일", "목요일", "금요일", "토요일" };

        public Settings Cfg;
        readonly FlipCard[] hh = { new FlipCard(), new FlipCard() };
        readonly FlipCard[] mm = { new FlipCard(), new FlipCard() };
        readonly FlipCard[] ss = { new FlipCard(), new FlipCard() };
        readonly FlipCard[] yy = { new FlipCard(), new FlipCard(), new FlipCard(), new FlipCard() };
        readonly FlipCard[] mo = { new FlipCard(), new FlipCard() };
        readonly FlipCard[] dd = { new FlipCard(), new FlipCard() };
        readonly FlipCard wd = new FlipCard();
        string ampm = "AM";

        readonly FontFamily digitFamily, koFamily;
        readonly FontStyle digitStyle;
        readonly bool ownsDigitFamily, ownsKoFamily;
        bool disposed;
        readonly Dictionary<string, GraphicsPath> pathCache = new Dictionary<string, GraphicsPath>();
        readonly Dictionary<string, float> emCache = new Dictionary<string, float>();

        // 번인 방지용 이동
        PointF drift, driftFrom, driftTo;
        long driftStart = -100000;
        long lastDriftPick;
        const int DriftMs = 8000;
        readonly Random rng = new Random(Guid.NewGuid().GetHashCode());

        IPhotoShow photos;                    // 사진 배경 (BgMode == 1)
        bool inPhotoPanel;                    // 사진 위 작은 시계 판을 그리는 중 (보여 줄 정보를 따로 고른 값으로 씀)
        bool TinyPanel { get { return inPhotoPanel && Cfg.PanelSize == 3; } }          // '아주 작게'는 시계만
        bool OnDate { get { return inPhotoPanel ? Cfg.PhotoShowDate && !TinyPanel : Cfg.ShowDate; } }
        bool OnWeather { get { return inPhotoPanel ? Cfg.PhotoShowWeather && !TinyPanel : Cfg.ShowWeather; } }
        bool OnSched { get { return inPhotoPanel ? Cfg.PhotoShowSched && !TinyPanel : Cfg.ShowSchedule; } }
        bool OnMeal { get { return inPhotoPanel ? Cfg.PhotoShowMeal && !TinyPanel : Cfg.ShowMeal; } }

        public readonly int Role;             // 이 모니터의 역할: 0 시계와 사진, 1 시계만, 2 사진만, 3 검은 화면
        public ClockRenderer(Settings cfg) : this(cfg, 0) { }

        public ClockRenderer(Settings cfg, int role)
        {
            Cfg = cfg;
            Role = role;
            if (cfg.BgMode == 1 && !string.IsNullOrEmpty(cfg.PhotoDir) && role != 1 && role != 3)
                photos = PhotoFactory.Create(cfg);
            digitFamily = PickFamily(out digitStyle, out ownsDigitFamily,
                "Bahnschrift SemiBold Condensed", "Bahnschrift SemiBold SemiConden", "Bahnschrift Condensed",
                "Bahnschrift", "Arial Narrow", "DejaVu Sans Condensed", "Arial");
            FontStyle dummy;
            koFamily = PickFamily(out dummy, out ownsKoFamily, "Malgun Gothic", "맑은 고딕", "Noto Sans CJK KR", "Gulim", "Arial");
        }

        static FontFamily PickFamily(out FontStyle style, out bool owned, params string[] names)
        {
            foreach (var n in names)
            {
                try
                {
                    var f = new FontFamily(n);
                    if (!f.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) { f.Dispose(); continue; }
                    style = f.IsStyleAvailable(FontStyle.Bold) && (n == "Arial Narrow" || n == "Arial" || n.StartsWith("DejaVu"))
                        ? FontStyle.Bold : FontStyle.Regular;
                    if (!f.IsStyleAvailable(style)) style = FontStyle.Regular;
                    owned = true;
                    return f;
                }
                catch { }
            }
            style = FontStyle.Bold;
            owned = false;
            return FontFamily.GenericSansSerif;
        }

        // 시간 갱신: 바뀐 것이 있으면 true
        DateTime shown = DateTime.Now;   // 화면에 보이는 시각 (일정·급식 기준일)

        public bool Update(DateTime t, long now)
        {
            shown = t;
            bool changed = false;
            int h = t.Hour;
            if (!Cfg.H24) { ampm = h < 12 ? "AM" : "PM"; h = h % 12; if (h == 0) h = 12; }
            changed |= SetGroup(hh, h.ToString("00"), now);
            changed |= SetGroup(mm, t.Minute.ToString("00"), now);
            changed |= SetGroup(ss, t.Second.ToString("00"), now);
            changed |= SetGroup(yy, t.Year.ToString("0000"), now);
            changed |= SetGroup(mo, t.Month.ToString("00"), now);
            changed |= SetGroup(dd, t.Day.ToString("00"), now);
            changed |= wd.Set(Days[(int)t.DayOfWeek], now);
            return changed;
        }

        static bool SetGroup(FlipCard[] g, string s, long now)
        {
            bool c = false;
            for (int i = 0; i < g.Length; i++) c |= g[i].Set(s[i].ToString(), now);
            return c;
        }

        /// 사진 준비·전환. 다시 그려야 하면 true
        public bool TickPhotos(long now, Size size)
        {
            return photos != null && photos.Tick(now, size);
        }

        public void LoadPhotoNowForTest(Size size) { if (photos != null) photos.LoadNowForTest(size); }

        /// 사진 배경일 때 ← / → 로 사진 넘기기. 처리했으면 true (화면보호기를 끄지 않음)
        public bool NavigatePhoto(int dir, long now) { return photos != null && photos.HasImage && photos.Navigate(dir, now); }

        public void DisposePhotos() { if (photos != null) { photos.Dispose(); photos = null; } }

        void ClearPathCache()
        {
            foreach (var p in pathCache.Values) if (p != null) p.Dispose();
            pathCache.Clear();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            DisposePhotos();
            ClearPathCache();
            emCache.Clear();
            if (ownsDigitFamily && digitFamily != null) digitFamily.Dispose();
            if (ownsKoFamily && koFamily != null) koFamily.Dispose();
        }

        public bool NeedsFrames(long now)
        {
            foreach (var g in new[] { hh, mm, ss, yy, mo, dd })
                foreach (var c in g) if (c.Animating(now)) return true;
            return wd.Animating(now) || (now - driftStart) < DriftMs || CornerFading(now) || RotFlipping(now) || SwapFlipping(now) || PanelAltFlipping(now) || (photos != null && photos.Fading);
        }

        public void TickDrift(long now, bool enabled)
        {
            if (!enabled) return;
            if (now - lastDriftPick >= 60000)
            {
                lastDriftPick = now;
                driftFrom = drift;
                driftTo = new PointF((float)(rng.NextDouble() - 0.5) * 0.06f, (float)(rng.NextDouble() - 0.5) * 0.06f);
                driftStart = now;
            }
            double p = Math.Min(1.0, (now - driftStart) / (double)DriftMs);
            p = p < 0.5 ? 2 * p * p : 1 - Math.Pow(-2 * p + 2, 2) / 2;
            drift = new PointF(driftFrom.X + (float)((driftTo.X - driftFrom.X) * p),
                               driftFrom.Y + (float)((driftTo.Y - driftFrom.Y) * p));
        }

        // ── 텍스트 경로 (원점 중심) ──
        GraphicsPath TextPath(string kind, string text, float targetH)
        {
            int key = (int)Math.Round(targetH);
            string ck = kind + "|" + text + "|" + key;
            GraphicsPath p;
            if (pathCache.TryGetValue(ck, out p)) return p;

            bool dig = kind == "digit" || kind == "temp";
            FontFamily fam = dig ? digitFamily : koFamily;
            FontStyle st = dig ? digitStyle : FontStyle.Bold;
            if (kind == "label" || kind == "corner" || kind == "info") st = FontStyle.Regular;
            if (!fam.IsStyleAvailable(st)) st = FontStyle.Regular;
            string refText = dig ? "0" : kind == "word" ? "요" : kind == "info" || kind == "infob" ? "가" : "년";

            float em;
            string ek = kind + "|" + key;
            RectangleF refB;
            if (!emCache.TryGetValue(ek, out em))
            {
                using (var rp = new GraphicsPath())
                {
                    rp.AddString(refText, fam, (int)st, 100f, PointF.Empty, StringFormat.GenericTypographic);
                    refB = rp.GetBounds();
                }
                em = refB.Height > 0 ? 100f * targetH / refB.Height : targetH;
                emCache[ek] = em;
            }
            using (var rp = new GraphicsPath())
            {
                rp.AddString(refText, fam, (int)st, em, PointF.Empty, StringFormat.GenericTypographic);
                refB = rp.GetBounds();
            }
            // 변형 글꼴(Bahnschrift 등)은 획이 겹친 윤곽을 가진 글자(4, 6 등)가 있어, 기본 채우기(Alternate)로는 겹친 자리가 구멍으로 빈다.
            // 겹쳐도 모두 채우는 Winding 으로 그린다 (0·6·8·9 의 안쪽 구멍은 윤곽 방향 때문에 그대로 비어 있음).
            p = new GraphicsPath(FillMode.Winding);
            p.AddString(text, fam, (int)st, em, PointF.Empty, StringFormat.GenericTypographic);
            var b = p.GetBounds();
            using (var m = new Matrix())
            {
                // 가로는 자기 글자 기준, 세로는 기준 글자 기준으로 가운데 정렬 (숫자 높이가 흔들리지 않게)
                m.Translate(-(b.X + b.Width / 2f), -(refB.Y + refB.Height / 2f));
                p.Transform(m);
            }
            pathCache[ck] = p;
            return p;
        }

        static GraphicsPath Rounded(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Max(0.5f, rad * 2);
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // 카드 반쪽: 위(upper) 또는 아래, 선택적으로 힌지 기준 세로 스케일
        void DrawHalf(Graphics g, RectangleF card, bool upper, string text, string kind, Color fg, float textH,
                      float scaleY, float shade)
        {
            if (scaleY < 0.01f) return;
            var saved = g.Save();
            float hinge = card.Y + card.Height / 2f;
            // 잘라낼 영역은 변형 전에 화면 좌표로 직접 계산 (GDI+ 구현마다 변형된 클립 처리가 달라서)
            float hh = card.Height / 2f * Math.Min(1f, scaleY);
            var visible = upper ? new RectangleF(card.X - 1, hinge - hh, card.Width + 2, hh)
                                : new RectangleF(card.X - 1, hinge, card.Width + 2, hh);
            g.SetClip(visible);
            if (scaleY < 0.999f)
            {
                g.TranslateTransform(0, hinge);
                g.ScaleTransform(1, scaleY);
                g.TranslateTransform(0, -hinge);
            }
            var half = upper ? new RectangleF(card.X, card.Y, card.Width, card.Height / 2f)
                             : new RectangleF(card.X, hinge, card.Width, card.Height / 2f);
            using (var rr = Rounded(card, card.Height * 0.06f))
            using (var br = new LinearGradientBrush(new PointF(0, card.Y - 1), new PointF(0, card.Bottom + 1), CardTop, CardBot))
                g.FillPath(br, rr);
            var tp = TextPath(kind, text, textH);
            var st2 = g.Save();
            g.TranslateTransform(card.X + card.Width / 2f, hinge);
            float tw = tp.GetBounds().Width, maxTw = card.Width * 0.88f;     // 카드가 좁으면 글자를 가로로만 눌러 맞춤
            if (tw > maxTw) g.ScaleTransform(maxTw / tw, 1f);
            using (var b = new SolidBrush(fg)) g.FillPath(b, tp);
            g.Restore(st2);
            if (shade > 0.003f)
                using (var sb = new SolidBrush(Color.FromArgb((int)(Math.Min(1f, shade) * 255), 0, 0, 0)))
                    g.FillRectangle(sb, half);
            g.Restore(saved);
        }

        static double EaseIn(double t) { return t * t; }
        static double EaseOut(double t) { return 1 - (1 - t) * (1 - t); }

        void DrawCard(Graphics g, RectangleF r, FlipCard c, string kind, Color fg, long now)
        {
            if (c.Cur == null) return;
            float textH = kind == "digit" ? r.Height * 0.62f : r.Height * 0.40f;

            // 그림자
            using (var sh = Rounded(new RectangleF(r.X, r.Y + r.Height * 0.03f, r.Width, r.Height), r.Height * 0.06f))
            using (var sb = new SolidBrush(Color.FromArgb(110, 0, 0, 0)))
                g.FillPath(sb, sh);

            double t = c.Progress(now);
            if (t >= 1.0)
            {
                DrawHalf(g, r, true, c.Cur, kind, fg, textH, 1, 0);
                DrawHalf(g, r, false, c.Cur, kind, fg, textH, 1, 0);
            }
            else
            {
                DrawHalf(g, r, true, c.Cur, kind, fg, textH, 1, 0);          // 뒤에서 기다리는 새 윗장
                double lowerShade = t < 0.5 ? 0 : 0.35 * (1 - (t - 0.5) * 2);
                DrawHalf(g, r, false, c.Prev, kind, fg, textH, 1, (float)lowerShade); // 아직 남아있는 이전 아랫장
                if (t < 0.5)
                {
                    double u = EaseIn(t / 0.5);
                    float s = (float)Math.Cos(u * Math.PI / 2);
                    DrawHalf(g, r, true, c.Prev, kind, fg, textH, s, (float)(u * 0.55)); // 접혀 내려가는 이전 윗장
                }
                else
                {
                    double u = EaseOut((t - 0.5) / 0.5);
                    float s = (float)Math.Sin(u * Math.PI / 2);
                    DrawHalf(g, r, false, c.Cur, kind, fg, textH, s, (float)((1 - u) * 0.45)); // 펼쳐지는 새 아랫장
                }
            }

            // 힌지 줄과 핀
            float hinge = r.Y + r.Height / 2f;
            float seamH = Math.Max(1.5f, r.Height * 0.012f);
            using (var sb = new SolidBrush(Seam))
            {
                g.FillRectangle(sb, r.X, hinge - seamH / 2f, r.Width, seamH);
                float pinH = r.Height * 0.08f, pinW = Math.Max(2f, r.Height * 0.015f);
                g.FillRectangle(sb, r.X - pinW / 2f, hinge - pinH / 2f, pinW, pinH);
                g.FillRectangle(sb, r.Right - pinW / 2f, hinge - pinH / 2f, pinW, pinH);
            }
        }

        // 모서리 문구 자리 바꾸기
        public const int CornerMs = 10 * 60 * 1000;   // 10분마다 자리 이동
        const int CornerFadeMs = 1500;                // 사라지고 나타나는 시간
        public long CornerOffsetMs;                   // 테스트용

        void CornerState(long now, out int layout, out float alpha)
        {
            long e = now + CornerOffsetMs + CornerFadeMs;   // 시작할 때는 이미 다 보이는 상태
            if (e < 0) e = 0;
            layout = (int)((e / CornerMs) % 4);
            long pos = e % CornerMs;
            if (pos < CornerFadeMs) alpha = pos / (float)CornerFadeMs;
            else if (pos > CornerMs - CornerFadeMs) alpha = (CornerMs - pos) / (float)CornerFadeMs;
            else alpha = 1f;
            alpha = alpha * alpha * (3 - 2 * alpha); // 부드럽게
        }

        bool CornerFading(long now)
        {
            long e = now + CornerOffsetMs + CornerFadeMs;
            long pos = e % CornerMs;
            return pos < CornerFadeMs + 50 || pos > CornerMs - CornerFadeMs - 50;
        }

        void DrawCorner(Graphics g, Brush b, string text, int corner, Rectangle bounds,
                        float capH, float margin, float cdx, float cdy)
        {
            if (string.IsNullOrEmpty(text)) return;
            var p = TextPath("corner", text, capH);
            float bw = p.GetBounds().Width;
            bool right = corner == 1 || corner == 3, bottom = corner >= 2;
            float x = right ? bounds.Right - margin - cdx - bw / 2f : bounds.X + margin + cdx + bw / 2f;
            float y = bottom ? bounds.Bottom - margin - cdy - capH / 2f : bounds.Y + margin + cdy + capH / 2f;
            var st = g.Save();
            g.TranslateTransform(x, y);
            g.FillPath(b, p);
            g.Restore(st);
        }
    }
}
