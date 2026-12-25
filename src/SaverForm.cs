// 화면보호기 창: 모니터마다 하나, 키·마우스로 끝내기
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
    // ───────────────────────── 화면 창 ─────────────────────────
    class SaverForm : Form
    {
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hWnd, out RECT r);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr child, IntPtr parent);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hWnd, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hWnd, int index, int value);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }

        readonly ClockRenderer renderer;
        static readonly List<SaverForm> All = new List<SaverForm>();   // 모니터마다 하나: 키를 누르면 모든 화면의 사진을 함께 넘김
        static bool exiting;
        readonly Timer timer = new Timer();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly IntPtr previewParent;
        Point? firstMouse;
        int lastSecond = -1;
        int infoVersion = -1;
        long nextRefresh = 0;
        readonly Settings cfg;

        public SaverForm(Rectangle bounds, Settings cfg, IntPtr previewParent, int role = 0)
        {
            this.previewParent = previewParent;
            this.cfg = cfg;
            renderer = new ClockRenderer(cfg, role);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(11, 12, 14);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);

            if (previewParent != IntPtr.Zero)
            {
                // 화면보호기 설정 창의 작은 모니터 그림 안에 자식 창으로 붙이기
                SetParent(Handle, previewParent);
                SetWindowLong(Handle, -16, GetWindowLong(Handle, -16) | 0x40000000); // GWL_STYLE |= WS_CHILD
                RECT r; GetClientRect(previewParent, out r);
                Size = new Size(r.R - r.L, r.B - r.T);
                Location = new Point(0, 0);
            }
            else
            {
                Bounds = bounds;
                TopMost = true;
                Cursor.Hide();
                MouseMove += OnMouseMoveExit;
                MouseDown += (s, e) => Close();
                KeyDown += (s, e) => Close();
                All.Add(this);
            }

            renderer.Update(DateTime.Now, -100000); // 시작할 때는 넘김 없이 바로 표시
            timer.Interval = Perf.Light ? 33 : 15;
            timer.Tick += OnTick;
            timer.Start();
        }

        // ← / → 는 사진 배경일 때 사진을 넘기고 화면보호기를 유지. 그 밖의 키는 KeyDown 에서 화면보호기 종료
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (previewParent == IntPtr.Zero && (keyData == Keys.Left || keyData == Keys.Right))
            {
                int dir = keyData == Keys.Left ? -1 : 1;
                bool handled = false;
                foreach (var f in All.ToArray())
                    if (!f.IsDisposed && f.renderer.NavigatePhoto(dir, f.clock.ElapsedMilliseconds)) { handled = true; f.Invalidate(); }
                if (handled) return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void OnMouseMoveExit(object s, MouseEventArgs e)
        {
            if (firstMouse == null) { firstMouse = e.Location; return; }
            var p = firstMouse.Value;
            if (Math.Abs(e.X - p.X) > 12 || Math.Abs(e.Y - p.Y) > 12) Close();
        }

        void OnTick(object s, EventArgs e)
        {
            int want = Perf.Light ? 33 : 15;                 // 가벼운 모드: 초당 약 30번만 다시 그림
            if (timer.Interval != want) timer.Interval = want;
            if (previewParent != IntPtr.Zero && !IsWindow(previewParent)) { Close(); return; }
            long now = clock.ElapsedMilliseconds;
            var t = DateTime.Now;
            bool changed = false;
            if (t.Second != lastSecond) { lastSecond = t.Second; changed = renderer.Update(t, now); }
            renderer.TickDrift(now, previewParent == IntPtr.Zero);
            // 날씨·일정·급식: 실행 중에는 1분마다 확인해서 오래된 것만 새로 받음 (미리보기 창은 저장된 정보만 사용)
            if (previewParent == IntPtr.Zero && now >= nextRefresh) { nextRefresh = now + 60000; InfoService.RefreshIfStale(cfg); Updater.CheckIfStale(cfg); }
            int ver = InfoService.Version;
            if (ver != infoVersion) { infoVersion = ver; changed = true; }
            if (renderer.TickPhotos(now, ClientSize)) changed = true;
            if (changed || renderer.NeedsFrames(now)) Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            long t0 = Stopwatch.GetTimestamp();
            renderer.Paint(e.Graphics, ClientRectangle, clock.ElapsedMilliseconds);
            if (previewParent == IntPtr.Zero) Perf.Sample((Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency, cfg);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Stop();
            timer.Dispose();
            renderer.Dispose();
            All.Remove(this);
            base.OnFormClosed(e);
            if (previewParent == IntPtr.Zero && !exiting)
            {
                exiting = true;
                foreach (var f in All.ToArray())
                    if (!f.IsDisposed) f.Close();
            }
            if (previewParent != IntPtr.Zero || All.Count == 0)
                Application.Exit();
        }
    }
}
