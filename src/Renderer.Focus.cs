// 그리기(3/4): 시계 중심 화면 (플립시계가 화면 높이의 약 70%)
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
        // ── 시계 중심 화면: 플립시계가 화면 높이의 약 70% ──
        // 가로: 맨 위 모서리 문구 / 위 띠 [날짜 | 날씨 | 일정] / 시계 한 줄 / 급식(시계 아래)
        // 세로: 모서리 문구 / 날짜 / 날씨 / 일정 / 시계 두 줄(시 위, 분 아래) / 급식
        // 카드 비율은 화면 비율에 맞춰 자동: 시계가 높이 70%가 되는 선에서 카드를 가능한 한 넓게 하고,
        // 간격을 좁혀 16:9 에서는 가로:세로 약 0.56:1 이 됨. 4:3 처럼 너무 좁아지면 시계를 조금 줄임.
        const float FocusRatioMin = 0.45f, FocusRatioMax = 0.62f;

        // 한 줄 시계(시:분[:초])의 가로 = 높이 × 이 값 (카드 비율 r 일 때)
        float ClockFactor(int groups, float r)
        {
            return 2 * groups * r + groups * 0.025f + (groups - 1) * 0.11f + (Cfg.H24 ? 0f : 0.19f);
        }

        void FocusDims(float availW, float hMax, int groups, out float h, out float r)
        {
            h = hMax;
            float fixedPart = ClockFactor(groups, 0f);
            r = (availW / h - fixedPart) / (2 * groups);
            if (r < FocusRatioMin) { r = FocusRatioMin; h = availW / ClockFactor(groups, r); }
            if (r > FocusRatioMax) r = FocusRatioMax;
        }

        // 한 줄 시계 그리기 (좁은 간격)
        void DrawClockRowC(Graphics g, float cx, float top, float h, float r, long now)
        {
            int groups = Cfg.ShowSeconds ? 3 : 2;
            float w = r * h, cg = 0.025f * h, gg = 0.03f * h, colonW = 0.05f * h;
            float ampmW = Cfg.H24 ? 0f : h * 0.16f + gg;
            float total = h * ClockFactor(groups, r);
            float x = cx - total / 2f;
            if (!Cfg.H24)
            {
                var a = TextPath("digit", ampm.Substring(0, 1), h * 0.08f);
                var m = TextPath("digit", ampm.Substring(1, 1), h * 0.08f);
                using (var b = new SolidBrush(Accent))
                {
                    var st = g.Save(); g.TranslateTransform(x + h * 0.07f, top + h * 0.10f); g.FillPath(b, a); g.Restore(st);
                    st = g.Save(); g.TranslateTransform(x + h * 0.07f, top + h * 0.22f); g.FillPath(b, m); g.Restore(st);
                }
                x += ampmW;
            }
            FlipCard[][] cgp = Cfg.ShowSeconds ? new[] { hh, mm, ss } : new[] { hh, mm };
            for (int gi = 0; gi < cgp.Length; gi++)
            {
                for (int i = 0; i < 2; i++)
                {
                    DrawCard(g, new RectangleF(x, top, w, h), cgp[gi][i], "digit", Digit, now);
                    x += w + (i == 0 ? cg : 0);
                }
                if (gi < cgp.Length - 1)
                {
                    x += gg;
                    float dr = h * 0.026f, ccx = x + colonW / 2f, cy = top + h / 2f;
                    using (var b = new SolidBrush(Color.FromArgb(180, Muted)))
                    {
                        g.FillEllipse(b, ccx - dr, cy - h * 0.12f - dr, 2 * dr, 2 * dr);
                        g.FillEllipse(b, ccx - dr, cy + h * 0.12f - dr, 2 * dr, 2 * dr);
                    }
                    x += colonW + gg;
                }
            }
        }

        // 세로 화면: 시·분(·초)을 위아래로 쌓은 시계
        void DrawClockStack(Graphics g, float cx, float top, float h, float w, float rowGap, long now)
        {
            FlipCard[][] cgp = Cfg.ShowSeconds ? new[] { hh, mm, ss } : new[] { hh, mm };
            float cg = 0.025f * h, y = top;
            for (int gi = 0; gi < cgp.Length; gi++)
            {
                float x = cx - (2 * w + cg) / 2f;
                for (int i = 0; i < 2; i++) { DrawCard(g, new RectangleF(x, y, w, h), cgp[gi][i], "digit", Digit, now); x += w + cg; }
                if (gi == 0 && !Cfg.H24)
                    DrawText(g, "infob", ampm == "AM" ? "오전" : "오후", h * 0.08f, Accent, cx - (2 * w + cg) / 2f + h * 0.06f, y + h * 0.07f);
                y += h + rowGap;
            }
        }

        // 날짜 블록. 가로: 연도(작게) / 날짜(크게) / 요일(주황) 세 줄, 세로: 한 줄 "11월 13일 금요일 2026년"을 가운데 정렬
        void DrawDateBlock(Graphics g, float x, float y, float bandH, bool inlineWeekday)
        {
            var now = shown;
            string year = now.Year + "년", date = now.Month + "월 " + now.Day + "일", wd = Days[(int)now.DayOfWeek];
            if (!inlineWeekday)
            {
                DrawText(g, "info", year, bandH * 0.15f, Muted, x, y + bandH * 0.12f);
                DrawText(g, "infob", date, bandH * 0.36f, Digit, x, y + bandH * 0.46f);
                DrawText(g, "infob", wd, bandH * 0.24f, Accent, x, y + bandH * 0.82f);
            }
            else
            {
                // x 는 가운데 기준
                float sd = bandH * 0.56f, sw = bandH * 0.44f, sy = bandH * 0.26f, gap = bandH * 0.28f;
                float wDate = Measure("infob", date, sd), wWd = Measure("infob", wd, sw), wYear = Measure("info", year, sy);
                float left = x - (wDate + gap + wWd + gap * 0.8f + wYear) / 2f, cy = y + bandH * 0.5f;
                DrawText(g, "infob", date, sd, Digit, left, cy);
                DrawText(g, "infob", wd, sw, Accent, left + wDate + gap, cy);
                DrawText(g, "info", year, sy, Muted, left + wDate + gap + wWd + gap * 0.8f, cy + bandH * 0.08f);
            }
        }

        float DateBlockWidth(float bandH, bool inlineWeekday)
        {
            float sample = Measure("infob", "00월 00일", inlineWeekday ? bandH * 0.56f : bandH * 0.36f);
            if (inlineWeekday) return sample;
            return Math.Max(sample, Measure("infob", "수요일", bandH * 0.24f));
        }

        // 급식 띠(시계 아래): 한 줄에 들어가면 크게, 아니면 줄 수를 늘리되 띠 높이 안에 맞춤
        void DrawFocusMeal(Graphics g, InfoView v, float cx, float top, float bandH, float availW, int maxLines, float maxS, long now)
        {
            const float LineK = 1.45f;                       // 줄 높이 = 글자 크기 × 1.45
            int lines = 1; float s = 0, dh = 0;
            // 글자를 조금(22%까지)만 줄이면 한 줄에 들어갈 때는 한 줄을 유지
            int note = AnyNote(v) ? 1 : 0;                   // 알레르기 요약 줄이 있으면 한 줄 더
            s = Math.Min(maxS, bandH / ((1 + note) * LineK)); dh = s / 0.27f;
            float need1 = MealWidth(v, dh, 1);
            if (need1 > availW && availW / need1 >= 0.78f)
            {
                dh *= availW / need1; s = dh * 0.27f;
                float lh = s * LineK;
                mealLinesForced = 1; mealLineK = LineK;
                DrawMealBand(g, v, cx, top + (bandH - (1 + note) * lh) / 2f, dh, availW / 0.86f, now);
                mealLinesForced = 0; mealLineK = 2.2f;
                return;
            }
            for (lines = 1; lines <= maxLines; lines++)
            {
                s = Math.Min(maxS, bandH / ((lines + note) * LineK));
                dh = s / 0.27f;
                if (MealWidth(v, dh, lines) <= availW) break;
            }
            if (lines > maxLines)                             // 줄을 최대로 늘려도 안 들어가면 글자를 줄임
            {
                lines = maxLines;
                s = Math.Min(maxS, bandH / ((lines + note) * LineK)); dh = s / 0.27f;
                dh *= availW / MealWidth(v, dh, lines);
            }
            s = dh * 0.27f;
            float lineH = s * LineK;
            mealLinesForced = lines; mealLineK = LineK;
            DrawMealBand(g, v, cx, top + (bandH - (lines + note) * lineH) / 2f, dh, availW / 0.86f, now);
            mealLinesForced = 0; mealLineK = 2.2f;
        }

        // 시계 중심 화면: 아래쪽 모서리의 버전 표기와 겹치지 않도록 급식 띠 폭을 줄임
        float MealW(float availW, Rectangle b)
        {
            float capH = CornerCapH(b.Width, b.Height) * 0.8f;
            float lw = TextPath("corner", VersionText(), capH).GetBounds().Width;
            float m = Math.Max(8f, b.Height * 0.012f) + Math.Abs(drift.X) * b.Width * 0.3f;
            return Math.Min(availW, b.Width - 2f * (lw + m + b.Width * 0.01f));
        }

        void PaintFocus(Graphics g, Rectangle b, long now)
        {
            float W = b.Width, H = b.Height;
            bool portrait = H > W * 1.05f;
            var v = BuildInfoView();
            bool wOn = v.Weather != null, sOn = v.SchedLine1 != null, mOn = v.MealMenu != null, dOn = OnDate;
            float availW = W * 0.94f;
            float cx = b.X + W / 2f + drift.X * W * 0.25f;
            float shiftY = drift.Y * H * 0.2f;
            int groups = Cfg.ShowSeconds ? 3 : 2;
            rotating = false; mealRotating = false; swapping = false; panelAlt = false;
            float corner = H * (portrait ? 0.022f : 0.04f);

            if (!portrait)
            {
                float topH = (wOn || sOn || dOn) ? H * 0.158f : 0f;
                float mealH = mOn ? H * 0.07f : 0f;
                float gap1 = topH > 0 ? H * 0.014f : 0f, gap2 = mOn ? H * 0.012f : 0f, bottom = H * 0.008f;
                float hMax = H - corner - topH - gap1 - gap2 - mealH - bottom;
                float h, r;
                FocusDims(availW, Math.Min(hMax, H * 0.82f), groups, out h, out r);
                float extra = hMax - h;                                           // 4:3 처럼 시계가 줄어든 만큼 위·아래 띠에 나눠 줌
                if (extra > 0) { if (topH > 0) topH += extra * 0.6f; if (mealH > 0) mealH += extra * 0.4f; else topH += extra * 0.4f; }
                float y = corner + shiftY;

                // ── 위 띠: 날짜 | 날씨 + 일정 ──
                if (topH > 0)
                {
                    float x0 = b.X + W * 0.035f, x1 = b.X + W - W * 0.035f;
                    float rightX0 = x0, rightW = x1 - x0;
                    if (dOn)
                    {
                        float dW = DateBlockWidth(topH, false);
                        DrawDateBlock(g, x0, y, topH, false);
                        float divX = x0 + dW + W * 0.025f;
                        if (wOn || sOn)
                            using (var pen = new Pen(Color.FromArgb(60, Muted), Math.Max(1f, topH * 0.012f)))
                                g.DrawLine(pen, divX, y + topH * 0.12f, divX, y + topH * 0.88f);
                        rightX0 = divX + W * 0.025f; rightW = x1 - rightX0;
                    }
                    if (wOn || sOn)
                    {
                        float wW, sW;
                        TopBandWidths(v, 100f, out wW, out sW);
                        float need100 = wW + sW + ((wOn && sOn) ? 90f : 0f);
                        float dh = Math.Min(topH / 0.95f, need100 > 0 ? rightW / need100 * 100f : topH);
                        DrawTopBand(g, v, rightX0 + rightW / 2f, y + topH / 2f, dh, rightW, now);
                    }
                    y += topH + gap1;
                }

                // ── 시계 ──
                DrawClockRowC(g, cx, y, h, r, now);
                y += h + gap2;

                // ── 급식 (시계 아래) ──
                if (mOn) DrawFocusMeal(g, v, cx, y, mealH, MealW(availW, b), 2, mealH * 0.46f, now);
            }
            else
            {
                // 세로: 모서리 / 날짜 / 날씨 / 일정 / 시계(두 줄 이상) / 급식
                float dateH = dOn ? H * 0.0625f : 0f, wsH = H * 0.0535f;
                var rows = new List<char>();
                if (dOn) rows.Add('D');
                if (wOn) rows.Add('W');
                if (sOn) rows.Add('S');
                float infoH = 0f;
                foreach (var rk in rows) infoH += rk == 'D' ? dateH : wsH;
                float mealH = mOn ? H * 0.073f : 0f, bottom = H * 0.008f;
                int sections = rows.Count + (mOn ? 1 : 0) + 1;                    // 간격 수 계산용 (+시계)
                float gapBase = H * 0.0072f;
                float clockTotal = H - corner - infoH - mealH - bottom - gapBase * sections;
                float rowGap = H * 0.015f;
                float h = (clockTotal - (groups - 1) * rowGap) / groups;
                float cg = 0.025f * h;
                float w = Math.Min(0.78f * h, (availW - cg) / 2f);
                h = Math.Min(h, w / 0.55f);                                       // 카드가 너무 넓어지지 않게
                float used = infoH + mealH + bottom + corner + h * groups + rowGap * (groups - 1);
                float gap = (H - used) / sections;                                // 남는 높이는 간격으로 고르게

                float y = corner + shiftY;
                // 날씨·일정 줄은 10분마다 위아래 자리를 바꿈 (번인 방지)
                bool sw = false, prevSw = false; float st = 1f;
                if (wOn && sOn) { swapping = true; SwapState(now, out sw, out prevSw, out st); }
                bool schedOnTop = st < 0.5f ? prevSw : sw;
                float flipY = st >= 1f ? 1f : (float)Math.Abs(Math.Cos(st * Math.PI));
                foreach (var rk0 in rows)
                {
                    char rk = rk0;
                    if ((rk == 'W' || rk == 'S') && wOn && sOn && schedOnTop) rk = rk == 'W' ? 'S' : 'W';
                    float rh = rk0 == 'D' ? dateH : wsH;
                    if (rk == 'D') DrawDateBlock(g, cx, y, rh, true);
                    else if (flipY >= 0.03f)
                    {
                        var gs = g.Save();
                        float ccy = y + rh / 2f;
                        if (flipY < 0.999f) { g.TranslateTransform(0, ccy); g.ScaleTransform(1, flipY); g.TranslateTransform(0, -ccy); }
                        DrawTopBandContent(g, v, cx, ccy, rh / 0.95f, availW, now, false, rk == 'W' ? 1 : 2);
                        g.Restore(gs);
                    }
                    y += rh + gap;
                }
                DrawClockStack(g, cx, y, h, w, rowGap, now);
                y += h * groups + rowGap * (groups - 1) + gap;
                if (mOn) DrawFocusMeal(g, v, cx, y, mealH, MealW(availW, b), 4, mealH * 0.30f, now);
            }
        }
    }
}
