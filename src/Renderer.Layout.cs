// 그리기(4/4): 화면 전체 배치(Paint), 사진 배경과 시계 판, 기본 화면, 모서리 문구와 버전 표기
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
        public void Paint(Graphics g, Rectangle bounds, long now)
        {
            if (pathCache.Count > 1500) ClearPathCache();   // 그리기 시작 전에 안전하게 경로 캐시 정리
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.CompositingQuality = CompositingQuality.HighQuality;

            if (Role == 3) { g.Clear(Color.Black); return; }                    // 검은 화면
            if (Role == 2 && !(photos != null && photos.HasImage))              // 사진만인데 아직 사진이 없을 때
            {
                g.Clear(Bg);
                DrawCorners(g, bounds, now, true);
                return;
            }
            if (photos != null && photos.HasImage)
            {
                // 사진 배경 + 모서리에 작은 시계 판
                photos.Draw(g, bounds, now);
                using (var dim = new SolidBrush(Color.FromArgb(38, 0, 0, 0))) g.FillRectangle(dim, bounds);   // 눈부심을 조금 줄임
                if (Role == 2) { DrawCorners(g, bounds, now, true); return; }   // 사진만: 시계 판 없이 학교·부서 문구와 버전만
                var panel = PanelRect(bounds, now);
                using (var rr = Rounded(panel, panel.Height * 0.06f))
                {
                    // 콜라주·타일처럼 사진이 복잡하거나 판이 아주 작으면, 뒤의 사진이 비쳐 시계가 가려 보이지 않도록 판을 거의 불투명하게
                    int panelAlpha = (Cfg.PhotoStyle != 0 || Cfg.PanelSize == 3) ? 238 : 170;
                    using (var bg = new SolidBrush(Color.FromArgb(panelAlpha, 10, 11, 13))) g.FillPath(bg, rr);
                    using (var pen = new Pen(Color.FromArgb(36, 255, 255, 255), Math.Max(1f, panel.Height * 0.004f))) g.DrawPath(pen, rr);
                }
                var inner = RectangleF.Inflate(panel, -panel.Width * 0.025f, -panel.Height * 0.03f);
                driftScale = 0f;                      // 판 안에서는 움직이지 않음 (판 자체가 움직임)
                inPhotoPanel = true;
                try { PaintContent(g, Rectangle.Round(inner), now); }
                finally { inPhotoPanel = false; }
                DrawCorners(g, bounds, now, true);
            }
            else
            {
                g.Clear(Bg);
                driftScale = 1f;
                if (Cfg.DisplaySize == 1)
                {
                    PaintFocus(g, bounds, now);
                    cornerMargin = Math.Max(8f, bounds.Height * 0.012f);
                    DrawCorners(g, bounds, now, false, true);
                    cornerMargin = 0f;
                }
                else
                {
                    PaintContent(g, bounds, now);
                    DrawCorners(g, bounds, now, false);
                }
            }
        }

        float driftScale = 1f;

        // 시계 판 위치: 화면의 30~46% 크기, 오른쪽 아래 / 왼쪽 아래 / 10분마다 번갈아. 판 자체도 1분마다 조금씩 이동
        bool PanelLeft(long now) { return Cfg.PanelPos == 1 || (Cfg.PanelPos == 2 && ((now + CornerOffsetMs + CornerMs / 2) / CornerMs) % 2 == 1); }

        RectangleF PanelRect(Rectangle b, long now)
        {
            float[] sizes = { 0.34f, 0.42f, 0.50f, 0.20f };
            int si = Math.Max(0, Math.Min(3, Cfg.PanelSize));
            float f = sizes[si];
            float pw = b.Width * f, ph = b.Height * f;
            if (b.Height > b.Width)
            {
                // 세로 모니터: 판을 가로로 넓게 만들어 시계가 작아지지 않게 함 (정보가 있으면 조금 더 높게)
                float[] pws = { 0.64f, 0.78f, 0.90f, 0.38f };
                bool info = si != 3 && (Cfg.PhotoShowWeather || Cfg.PhotoShowSched || Cfg.PhotoShowMeal || Cfg.PhotoShowDate);
                pw = b.Width * pws[si];
                ph = Math.Min(b.Height * 0.5f, pw * (info ? 0.85f : 0.56f));
            }
            float m = Math.Min(b.Width, b.Height) * (Cfg.PanelSize == 3 ? 0.022f : 0.035f);
            bool left = PanelLeft(now);
            float dx = Math.Abs(drift.X) * b.Width * 0.35f, dy = Math.Abs(drift.Y) * b.Height * 0.35f;
            float x = left ? b.X + m + dx : b.Right - m - pw - dx;
            float y = b.Bottom - m - ph - dy;
            return new RectangleF(x, y, pw, ph);
        }

        void PaintContent(Graphics g, Rectangle bounds, long now)
        {
            float W = bounds.Width, Hs = bounds.Height;
            if (W < 10 || Hs < 10) return;

            // ── 크기 계산 (웹 버전과 같은 비율) ──
            bool portrait = Hs > W;
            float h = Cfg.ShowSeconds ? Math.Min(0.36f * Hs, 0.14f * W) : Math.Min(0.40f * Hs, 0.19f * W);
            if (portrait) h = Cfg.ShowSeconds ? Math.Min(0.22f * Hs, 0.14f * W) : Math.Min(0.22f * Hs, 0.19f * W);
            float dh = Math.Max(Math.Min(30f, Hs * 0.08f), Math.Min(130f, Math.Min(0.10f * Hs, 0.048f * W)));
            if (Cfg.ShowSeconds == false) dh = Math.Max(dh, Math.Min(0.10f * Hs, 0.058f * W));
            // 작은 시계 판 안에서는 날씨·일정·급식 글자가 너무 작아지지 않도록 정보 줄을 키우고 시계는 조금 줄임
            if (driftScale == 0f) { dh = Math.Min(dh * 1.5f, Hs * 0.16f); h *= 0.95f; }

            // ── 추가 정보: 위 띠(날씨·일정) / 아래 띠(급식) ──
            var view = BuildInfoView();
            bool topOn = view.Weather != null || view.SchedLine1 != null;
            bool mealOn = view.MealMenu != null;
            int mealLines = mealOn ? MealLineCount(view, dh, W) : 0;
            // 세로로 다 들어가지 않으면 전체를 같은 비율로 줄임
            bool dateOn = OnDate;
            float stackH = h * (1f + (topOn ? 0.16f : 0f) + (dateOn ? 0.18f : 0f))
                         + dh * ((topOn ? 0.95f : 0f) + (dateOn ? 1f : 0f) + (mealOn ? 0.5f + mealLines * 0.5f : 0f));
            float avail = Hs * 0.80f;
            if (stackH > avail) { float k = avail / stackH; h *= k; dh *= k; stackH = avail; }
            else if (inPhotoPanel && !topOn && !mealOn)
            {
                // 시계(와 날짜)만 보일 때는 판이 휑하지 않도록 판 크기에 맞춰 키운다
                float wide = Math.Max(ClockWidth(h), dateOn ? DateWidth(dh) : 0f);
                float k = Math.Min(Math.Min(avail / stackH, W * 0.90f / wide), 2.6f);
                if (k > 1f) { h *= k; dh *= k; stackH *= k; }
            }

            float w = h * 0.7f;
            float cardGap = w * 0.06f, groupGap = w * 0.12f, colonW = h * 0.06f + w * 0.12f;

            int groups = Cfg.ShowSeconds ? 3 : 2;
            float groupW = 2 * w + cardGap;
            float ampmW = Cfg.H24 ? 0 : h * 0.16f + groupGap;
            float clockW = ampmW + groups * groupW + (groups - 1) * (colonW + 2 * groupGap);

            float dateGapV = h * 0.18f;
            float topBandH = topOn ? dh * 0.95f : 0f, topGap = topOn ? h * 0.16f : 0f;

            float ox = bounds.X + W / 2f + drift.X * W * driftScale;
            float oy = bounds.Y + Hs / 2f + drift.Y * Hs * driftScale;
            float bandTop = oy - stackH / 2f;
            float top = bandTop + topBandH + topGap;      // 시계 카드 윗변

            rotating = false; mealRotating = false; swapping = false; panelAlt = false;
            if (topOn) DrawTopBand(g, view, ox, bandTop + topBandH / 2f, dh, Math.Min(W * 0.92f, Math.Max(clockW, W * 0.62f)), now);
            if (mealOn)
            {
                float mealTop = top + h + (dateOn ? dateGapV + dh : 0f) + dh * 0.5f;
                DrawMealBand(g, view, ox, mealTop, dh, W, now);
            }

            DrawClockRow(g, ox, top, h, now);
            if (dateOn) DrawDateRow(g, ox, top + h + dateGapV, dh, now);
        }

        // ── 시계 줄 / 날짜 줄 (기본 화면용) ──
        float ClockWidth(float h)
        {
            float w = h * 0.7f, cardGap = w * 0.06f, groupGap = w * 0.12f, colonW = h * 0.06f + w * 0.12f;
            int groups = Cfg.ShowSeconds ? 3 : 2;
            float ampmW = Cfg.H24 ? 0 : h * 0.16f + groupGap;
            return ampmW + groups * (2 * w + cardGap) + (groups - 1) * (colonW + 2 * groupGap);
        }

        float DateWidth(float dh)
        {
            float dw = dh * 0.7f, dCardGap = dw * 0.05f, dUnitGap = dw * 0.35f, dLblGap = dw * 0.12f, lblW = dh * 0.36f;
            return (4 * dw + 3 * dCardGap) + (2 * dw + dCardGap) * 2 + 3 * (dLblGap + lblW) + 3 * dUnitGap + dh * 2.1f;
        }

        void DrawClockRow(Graphics g, float cx, float top, float h, long now)
        {
            float w = h * 0.7f;
            float cardGap = w * 0.06f, groupGap = w * 0.12f, colonW = h * 0.06f + w * 0.12f;
            float ampmW = Cfg.H24 ? 0 : h * 0.16f + groupGap;
            float x = cx - ClockWidth(h) / 2f;
            if (!Cfg.H24)
            {
                var a = TextPath("digit", ampm.Substring(0, 1), h * 0.10f);
                var m = TextPath("digit", ampm.Substring(1, 1), h * 0.10f);
                using (var b = new SolidBrush(Accent))
                {
                    var s = g.Save(); g.TranslateTransform(x + h * 0.08f, top + h * 0.12f); g.FillPath(b, a); g.Restore(s);
                    s = g.Save(); g.TranslateTransform(x + h * 0.08f, top + h * 0.27f); g.FillPath(b, m); g.Restore(s);
                }
                x += ampmW;
            }
            FlipCard[][] cg = Cfg.ShowSeconds ? new[] { hh, mm, ss } : new[] { hh, mm };
            for (int gi = 0; gi < cg.Length; gi++)
            {
                for (int i = 0; i < 2; i++)
                {
                    DrawCard(g, new RectangleF(x, top, w, h), cg[gi][i], "digit", Digit, now);
                    x += w + (i == 0 ? cardGap : 0);
                }
                if (gi < cg.Length - 1)
                {
                    x += groupGap;
                    float r = h * 0.03f, ccx = x + colonW / 2f, cy = top + h / 2f;
                    using (var b = new SolidBrush(Color.FromArgb(180, Muted)))
                    {
                        g.FillEllipse(b, ccx - r, cy - h * 0.13f - r, 2 * r, 2 * r);
                        g.FillEllipse(b, ccx - r, cy + h * 0.13f - r, 2 * r, 2 * r);
                    }
                    x += colonW + groupGap;
                }
            }
        }

        void DrawDateRow(Graphics g, float cx, float dy, float dh, long now)
        {
            float dw = dh * 0.7f;
            float dCardGap = dw * 0.05f, dUnitGap = dw * 0.35f, dLblGap = dw * 0.12f;
            float lblH = dh * 0.24f, lblW = dh * 0.36f, wordW = dh * 2.1f;
            float dx = cx - DateWidth(dh) / 2f;
            FlipCard[][] dg = { yy, mo, dd };
            string[] lbl = { "년", "월", "일" };
            for (int gi = 0; gi < 3; gi++)
            {
                for (int i = 0; i < dg[gi].Length; i++)
                {
                    DrawCard(g, new RectangleF(dx, dy, dw, dh), dg[gi][i], "digit", Digit, now);
                    dx += dw + (i < dg[gi].Length - 1 ? dCardGap : 0);
                }
                dx += dLblGap;
                var lp = TextPath("label", lbl[gi], lblH);
                using (var b = new SolidBrush(Muted))
                {
                    var st = g.Save();
                    g.TranslateTransform(dx + lblW / 2f, dy + dh - dh * 0.06f - lblH / 2f);
                    g.FillPath(b, lp);
                    g.Restore(st);
                }
                dx += lblW + dUnitGap;
            }
            DrawCard(g, new RectangleF(dx, dy, wordW, dh), wd, "word", Accent, now);
        }

        // 모서리 문구(학교·부서) 글자 높이: 화면의 짧은 변 기준으로 고정.
        // 기본 화면·시계 중심 화면, 가로·세로 어느 경우에도 같은 크기 (1080p 에서 약 22px)
        static float CornerCapH(float W, float Hs) { return Math.Max(6f, Math.Min(40f, Math.Min(W, Hs) * 0.02f)); }

        // ── 모서리 문구: 10분마다 자리를 바꿔 번인 방지. 사진 배경일 때는 위쪽 두 모서리만 쓰고 그림자를 넣음 ──
        float cornerMargin;                   // 0 이면 자동, 아니면 모서리 여백 지정 (시계 중심 화면)

        void DrawCorners(Graphics g, Rectangle bounds, long now, bool onPhoto) { DrawCorners(g, bounds, now, onPhoto, onPhoto); }

        void DrawCorners(Graphics g, Rectangle bounds, long now, bool onPhoto, bool topOnly)
        {
            float W = bounds.Width, Hs = bounds.Height;
            float capH = CornerCapH(W, Hs);
            float margin = cornerMargin > 0f ? cornerMargin : Math.Max(8f, Math.Min(W, Hs) * 0.035f);
            float cdx = Math.Abs(drift.X) * W * 0.3f, cdy = Math.Abs(drift.Y) * Hs * 0.3f; // 자리 안에서도 조금씩 이동
            int layout; float alpha;
            CornerState(now, out layout, out alpha);
            // 모서리 번호: 0 왼쪽 위, 1 오른쪽 위, 2 왼쪽 아래, 3 오른쪽 아래
            int[][] layouts = topOnly ? new[] { new[] { 0, 1 }, new[] { 1, 0 }, new[] { 0, 1 }, new[] { 1, 0 } }
                                      : new[] { new[] { 0, 1 }, new[] { 2, 3 }, new[] { 1, 0 }, new[] { 3, 2 } };
            if (alpha > 0.01f)
            {
                if (onPhoto)
                {
                    var st = g.Save();
                    float off = Math.Max(1f, capH * 0.07f);
                    g.TranslateTransform(off, off);
                    using (var sh = new SolidBrush(Color.FromArgb((int)(alpha * 170), 0, 0, 0)))
                    {
                        DrawCorner(g, sh, Cfg.LeftText, layouts[layout][0], bounds, capH, margin, cdx, cdy);
                        DrawCorner(g, sh, Cfg.RightText, layouts[layout][1], bounds, capH, margin, cdx, cdy);
                    }
                    g.Restore(st);
                }
                using (var b = new SolidBrush(onPhoto ? Color.FromArgb((int)(alpha * 235), 236, 235, 230) : Color.FromArgb((int)(alpha * 255), Muted)))
                {
                    DrawCorner(g, b, Cfg.LeftText, layouts[layout][0], bounds, capH, margin, cdx, cdy);
                    DrawCorner(g, b, Cfg.RightText, layouts[layout][1], bounds, capH, margin, cdx, cdy);
                }
            }
            DrawVersion(g, bounds, now, onPhoto, topOnly, layouts[layout][0], capH, margin, cdx, cdy, alpha);
        }

        // 모서리 문구: "배정플립 1.5.3" (새 버전이 있으면 "배정플립 1.5.3  ·  새 버전 1.5.4")
        string VersionText()
        {
            string t = Settings.AppName + " " + Settings.Version;
            string n = Cfg.ShowUpdateNotice ? Updater.PendingVersion : null;
            return n == null ? t : t + "  ·  새 버전 " + n;
        }

        // 남은 모서리에 "배정플립 1.5" 표기 (설치된 버전을 알아보기 위함)
        //  - 기본 화면: 학교 이름 모서리의 대각선 반대편 (학교·부서와 함께 10분마다 자리 이동)
        //  - 사진 배경: 시계 판의 반대쪽 아래 모서리
        //  - 시계 중심 화면: 아래쪽 모서리 (학교 이름의 반대 대각선)
        void DrawVersion(Graphics g, Rectangle bounds, long now, bool onPhoto, bool topOnly, int schoolCorner,
                         float capH, float margin, float cdx, float cdy, float alpha)
        {
            string text = VersionText();
            bool hasNew = Cfg.ShowUpdateNotice && Updater.PendingVersion != null;
            int corner = onPhoto ? (PanelLeft(now) ? 3 : 2) : 3 - schoolCorner;
            if (!onPhoto && topOnly) corner = 2 + (corner & 1);
            float c = capH * 0.8f;
            if (onPhoto)
            {
                var st = g.Save();
                float off = Math.Max(1f, c * 0.07f);
                g.TranslateTransform(off, off);
                using (var sh = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) DrawCorner(g, sh, text, corner, bounds, c, margin, 0f, 0f);
                g.Restore(st);
                using (var b = new SolidBrush(hasNew ? Color.FromArgb(240, Accent) : Color.FromArgb(200, 236, 235, 230))) DrawCorner(g, b, text, corner, bounds, c, margin, 0f, 0f);
            }
            else
            {
                using (var b = new SolidBrush(Color.FromArgb((int)(alpha * 255), hasNew ? Accent : Muted))) DrawCorner(g, b, text, corner, bounds, c, margin, cdx, cdy);
            }
        }
    }
}
