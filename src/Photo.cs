// 사진 배경 슬라이드쇼: 지정한 폴더의 사진을 무작위 순서로 화면 크기에 맞춰 미리 그려 두고,
// 정해진 간격마다 천천히 겹치며(크로스페이드) 다음 사진으로 바꿉니다.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;

namespace BaejeongFlip
{
    // 사진 배경 방식이 공통으로 쓰는 기능
    interface IPhotoShow : IDisposable
    {
        bool HasImage { get; }
        bool NoPhotos { get; }
        bool Fading { get; }                         // 넘어가는 동안 true (계속 다시 그려야 함)
        string CurrentPath { get; }
        bool Tick(long now, Size size);
        void Draw(Graphics g, Rectangle b, long now);
        bool Navigate(int dir, long now);
        void LoadNowForTest(Size size);
    }

    static class PhotoLib
    {
        public static readonly string[] Exts = { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff" };
        public const int MaxFiles = 5000;

        public static List<string> Scan(string dir, bool includeSub, Random rng)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return list;
            var stack = new Stack<string>();
            stack.Push(dir);
            while (stack.Count > 0 && list.Count < MaxFiles)
            {
                string d = stack.Pop();
                try
                {
                    foreach (var f in Directory.GetFiles(d))
                    {
                        string ext = Path.GetExtension(f).ToLowerInvariant();
                        if (Array.IndexOf(Exts, ext) >= 0) list.Add(f);
                        if (list.Count >= MaxFiles) break;
                    }
                    if (includeSub)
                        foreach (var sd in Directory.GetDirectories(d)) stack.Push(sd);
                }
                catch { /* 권한이 없는 폴더는 건너뜀 */ }
            }
            Shuffle(list, rng);
            return list;
        }

        public static void Shuffle(List<string> l, Random rng)
        {
            for (int i = l.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                var t = l[i]; l[i] = l[j]; l[j] = t;
            }
        }

        // 사진을 화면 크기에 맞춰 한 번만 그려 둠 (매 프레임 축소하지 않도록)
        // fitMode: 0 화면 채우기(넘치는 부분은 잘림), 1 사진 전체(남는 곳은 검게), 2 자동(사진과 화면의 방향이 같으면 채우기, 다르면 사진 전체 + 흐린 배경)
        public static Bitmap Render(string path, Size t, int fitMode)
        {
            byte[] data = File.ReadAllBytes(path);          // 파일을 잠그지 않도록 메모리로 읽음
            using (var ms = new MemoryStream(data))
            using (var img = Image.FromStream(ms, false, false))
            {
                ApplyExifOrientation(img, data);
                var bmp = new Bitmap(t.Width, t.Height, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(bmp))
                using (var ia = new ImageAttributes())
                {
                    g.Clear(Color.Black);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    ia.SetWrapMode(WrapMode.TileFlipXY);      // 가장자리 번짐 방지
                    float sx = t.Width / (float)img.Width, sy = t.Height / (float)img.Height;
                    bool sameShape = (img.Width >= img.Height) == (t.Width >= t.Height);
                    bool fit = fitMode == 1 || (fitMode == 2 && !sameShape);
                    if (fitMode == 2 && !sameShape) DrawBlurBackdrop(g, img, t);   // 검은 띠 대신 같은 사진을 흐리게 키워 깔기
                    float sc = fit ? Math.Min(sx, sy) : Math.Max(sx, sy);
                    float w = img.Width * sc, h = img.Height * sc;
                    var dest = new Rectangle((int)Math.Round((t.Width - w) / 2f), (int)Math.Round((t.Height - h) / 2f),
                                             (int)Math.Round(w), (int)Math.Round(h));
                    g.DrawImage(img, dest, 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
                }
                return bmp;
            }
        }

        // 같은 사진을 화면을 채우도록 작게 줄인 뒤, 부드럽게(쌍선형) 키워서 흐린 배경으로 깔고 조금 어둡게 함
        // (그리기 라이브러리의 확대 방식에 따라 네모가 보이지 않도록 직접 계산)
        static void DrawBlurBackdrop(Graphics g, Image img, Size t)
        {
            int bw = Math.Max(8, t.Width / 24), bh = Math.Max(8, t.Height / 24);
            using (var small = new Bitmap(bw, bh, PixelFormat.Format32bppPArgb))
            {
                using (var sg = Graphics.FromImage(small))
                {
                    sg.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    float k = Math.Max(bw / (float)img.Width, bh / (float)img.Height);
                    float w = img.Width * k, h = img.Height * k;
                    sg.DrawImage(img, new RectangleF((bw - w) / 2f, (bh - h) / 2f, w, h));
                }
                var sd = small.LockBits(new Rectangle(0, 0, bw, bh), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                var src = new int[bw * bh];
                System.Runtime.InteropServices.Marshal.Copy(sd.Scan0, src, 0, src.Length);
                small.UnlockBits(sd);
                // 가벼운 모드: 1/4 크기로만 계산하고 그릴 때 부드럽게 키움 (이미 흐린 그림이라 차이가 거의 없음)
                int ow = t.Width, oh = t.Height;
                if (Perf.Light) { ow = Math.Max(8, t.Width / 4); oh = Math.Max(8, t.Height / 4); }
                var dst = new int[ow * oh];
                const int Dark = 160;                                    // 어둡게 (0~255, 클수록 밝음)
                for (int y = 0; y < oh; y++)
                {
                    float fy = (y + 0.5f) * bh / oh - 0.5f;
                    int y0 = Math.Max(0, Math.Min(bh - 1, (int)Math.Floor(fy))), y1 = Math.Min(bh - 1, y0 + 1);
                    float wy = Math.Max(0f, Math.Min(1f, fy - y0));
                    for (int x = 0; x < ow; x++)
                    {
                        float fx2 = (x + 0.5f) * bw / ow - 0.5f;
                        int x0 = Math.Max(0, Math.Min(bw - 1, (int)Math.Floor(fx2))), x1 = Math.Min(bw - 1, x0 + 1);
                        float wx = Math.Max(0f, Math.Min(1f, fx2 - x0));
                        int c00 = src[y0 * bw + x0], c10 = src[y0 * bw + x1], c01 = src[y1 * bw + x0], c11 = src[y1 * bw + x1];
                        int r = 0, gg = 0, bb = 0;
                        for (int ch = 0; ch < 3; ch++)
                        {
                            int sh = ch * 8;
                            float v = (((c00 >> sh) & 255) * (1 - wx) + ((c10 >> sh) & 255) * wx) * (1 - wy)
                                    + (((c01 >> sh) & 255) * (1 - wx) + ((c11 >> sh) & 255) * wx) * wy;
                            int iv = (int)(v * Dark / 255f);
                            if (ch == 0) bb = iv; else if (ch == 1) gg = iv; else r = iv;
                        }
                        dst[y * ow + x] = unchecked((int)0xFF000000) | (r << 16) | (gg << 8) | bb;
                    }
                }
                using (var back = new Bitmap(ow, oh, PixelFormat.Format32bppPArgb))
                {
                    var bd = back.LockBits(new Rectangle(0, 0, ow, oh), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                    System.Runtime.InteropServices.Marshal.Copy(dst, 0, bd.Scan0, dst.Length);
                    back.UnlockBits(bd);
                    g.CompositingMode = CompositingMode.SourceCopy;
                    if (ow != t.Width) g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(back, 0, 0, t.Width, t.Height);
                    g.CompositingMode = CompositingMode.SourceOver;
                }
            }
        }

        // 사진이 가로형이면 true (휴대폰 회전 정보 반영). 읽을 수 없으면 true
        public static bool IsLandscape(string path)
        {
            try
            {
                byte[] data = File.ReadAllBytes(path);
                using (var ms = new MemoryStream(data))
                using (var img = Image.FromStream(ms, false, false))
                {
                    int o = JpegOrientation(data);
                    bool swap = o >= 5 && o <= 8;
                    int w = swap ? img.Height : img.Width, h = swap ? img.Width : img.Height;
                    return w >= h;
                }
            }
            catch { return true; }
        }

        // box 안에 그리기. cover=true 면 box 를 꽉 채우도록 잘라서(타일용), false 면 비율을 지켜 box 안에 들어가게(콜라주용, 결과 크기는 사진 비율)
        public static Bitmap RenderBox(string path, Size box, bool cover)
        {
            byte[] data = File.ReadAllBytes(path);
            using (var ms = new MemoryStream(data))
            using (var img = Image.FromStream(ms, false, false))
            {
                ApplyExifOrientation(img, data);
                float sx = box.Width / (float)img.Width, sy = box.Height / (float)img.Height;
                float sc = cover ? Math.Max(sx, sy) : Math.Min(sx, sy);
                float w = img.Width * sc, h = img.Height * sc;
                var bmp = cover ? new Bitmap(box.Width, box.Height, PixelFormat.Format32bppPArgb)
                                : new Bitmap(Math.Max(1, (int)Math.Round(w)), Math.Max(1, (int)Math.Round(h)), PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(bmp))
                using (var ia = new ImageAttributes())
                {
                    g.Clear(Color.Black);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    var dest = new Rectangle((int)Math.Round((bmp.Width - w) / 2f), (int)Math.Round((bmp.Height - h) / 2f),
                                             (int)Math.Round(w), (int)Math.Round(h));
                    g.DrawImage(img, dest, 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
                }
                return bmp;
            }
        }

        // 휴대폰 사진의 회전 정보(EXIF Orientation) 반영.
        // JPEG 파일에서 직접 읽고, 못 읽으면 GDI+ 속성을 씀 (환경에 따라 GDI+가 EXIF를 못 읽는 경우가 있음)
        public static void ApplyExifOrientation(Image img, byte[] data)
        {
            const int OrientationId = 0x0112;
            int o = JpegOrientation(data);
            if (o == 0)
            {
                try
                {
                    if (Array.IndexOf(img.PropertyIdList, OrientationId) >= 0) o = img.GetPropertyItem(OrientationId).Value[0];
                }
                catch { }
            }
            RotateFlipType rf;
            switch (o)
            {
                case 2: rf = RotateFlipType.RotateNoneFlipX; break;
                case 3: rf = RotateFlipType.Rotate180FlipNone; break;
                case 4: rf = RotateFlipType.Rotate180FlipX; break;
                case 5: rf = RotateFlipType.Rotate90FlipX; break;
                case 6: rf = RotateFlipType.Rotate90FlipNone; break;
                case 7: rf = RotateFlipType.Rotate270FlipX; break;
                case 8: rf = RotateFlipType.Rotate270FlipNone; break;
                default: return;
            }
            img.RotateFlip(rf);
        }

        // JPEG 의 APP1(Exif) → TIFF IFD0 에서 Orientation(0x0112) 값을 찾음. 없으면 0
        static int JpegOrientation(byte[] d)
        {
            try
            {
                if (d.Length < 4 || d[0] != 0xFF || d[1] != 0xD8) return 0;
                int i = 2;
                while (i + 4 <= d.Length && d[i] == 0xFF)
                {
                    int marker = d[i + 1];
                    int len = (d[i + 2] << 8) | d[i + 3];
                    if (marker == 0xDA || marker == 0xD9) break;          // 영상 데이터 시작
                    if (marker == 0xE1 && len >= 8 && i + 10 <= d.Length &&
                        d[i + 4] == 'E' && d[i + 5] == 'x' && d[i + 6] == 'i' && d[i + 7] == 'f')
                    {
                        int t = i + 10;                                   // TIFF 헤더
                        bool le = d[t] == 'I';
                        Func<int, int> U16 = o => le ? d[o] | (d[o + 1] << 8) : (d[o] << 8) | d[o + 1];
                        Func<int, int> U32 = o => le ? d[o] | (d[o + 1] << 8) | (d[o + 2] << 16) | (d[o + 3] << 24)
                                                     : (d[o] << 24) | (d[o + 1] << 16) | (d[o + 2] << 8) | d[o + 3];
                        int ifd = t + U32(t + 4);
                        int n = U16(ifd);
                        for (int k = 0; k < n; k++)
                        {
                            int e = ifd + 2 + k * 12;
                            if (e + 12 > d.Length) break;
                            if (U16(e) == 0x0112) return U16(e + 8);
                        }
                        return 0;
                    }
                    i += 2 + len;
                }
            }
            catch { }
            return 0;
        }
    }

    class PhotoShow : IPhotoShow
    {
        const int FadeMs = 1500;            // 자동 넘김
        const int FastFadeMs = 450;         // ← / → 키로 넘길 때
        const int SlideMs = 1000;           // 옆으로 밀기

        readonly string dir;
        readonly bool includeSub;
        readonly int fit;                   // 맞춤: 0 채우기, 1 사진 전체, 2 자동
        readonly int fx;                    // 넘기는 효과: 0 부드럽게 겹치기, 1 옆으로 밀기, 2 천천히 확대하며 겹치기
        long lastZoomFrame;
        readonly long intervalMs;
        readonly Random rng = new Random(Guid.NewGuid().GetHashCode());

        List<string> files;
        int pos;
        Bitmap cur, next, pending;          // pending: 백그라운드에서 다 그린 다음 사진
        // 보여 준 사진 기록: ← 키로 실제로 앞에 보였던 사진으로 돌아가기 위해
        readonly List<string> history = new List<string>();
        readonly object histLock = new object();
        int histIdx = -1;                   // 지금 보이는 사진의 기록 위치
        int pendingIdx = -1;                // pending 사진의 기록 위치
        int fadeMs = FadeMs;
        bool pendingFast;
        Size target;
        long shownAt, fadeStart = -1;
        int loading;
        volatile bool noPhotos;

        public PhotoShow(string dir, bool includeSub, int fit, int intervalSec, int fx)
        {
            this.fx = (Perf.Light && fx == 2) ? 0 : fx;       // 가벼운 모드: 천천히 확대(계속 다시 그림) 대신 겹치기
            this.dir = dir;
            this.includeSub = includeSub;
            this.fit = fit;
            intervalMs = Math.Max(5, intervalSec) * 1000L;
        }

        /// 지금 보이는 사진 경로 (확인용)
        public string CurrentPath { get { lock (histLock) return histIdx >= 0 && histIdx < history.Count ? history[histIdx] : null; } }

        /// 보여 줄 사진이 준비됐는지
        public bool HasImage { get { return cur != null; } }
        /// 폴더가 없거나 사진이 한 장도 없음 → 검은 바탕으로 표시
        public bool NoPhotos { get { return noPhotos; } }
        public bool Fading { get { return next != null; } }

        /// 매 프레임 호출. 다시 그려야 하면 true
        public bool Tick(long now, Size size)
        {
            if (size.Width < 4 || size.Height < 4 || noPhotos) return false;
            bool changed = false;
            if (size != target)
            {
                target = size;
                DisposeAll();
                changed = true;
            }
            // 크로스페이드 끝
            if (next != null && now - fadeStart >= fadeMs)
            {
                cur.Dispose();
                cur = next; next = null; fadeStart = -1; shownAt = now;
                changed = true;
            }
            // 다 그려진 사진 받기
            var ready = Interlocked.Exchange(ref pending, null);
            if (ready != null)
            {
                if (ready.Size != target) ready.Dispose();
                else
                {
                    histIdx = pendingIdx;
                    if (cur == null) { cur = ready; shownAt = now; }
                    else { next = ready; fadeStart = now; fadeMs = pendingFast ? FastFadeMs : (fx == 1 ? SlideMs : FadeMs); }
                }
                changed = true;
            }
            // 다음 사진 준비 시작 (← 키로 돌아갔다면 기록에 있는 다음 사진부터)
            if (Interlocked.CompareExchange(ref loading, 0, 0) == 0 && next == null)
            {
                if (cur == null || now - shownAt >= intervalMs) StartLoad(target, histIdx + 1, false);
            }
            if (fx == 2 && cur != null && now - lastZoomFrame >= 66) { lastZoomFrame = now; changed = true; }   // 천천히 확대: 약 15프레임/초
            return changed || next != null;
        }

        public void Draw(Graphics g, Rectangle b, long now)
        {
            if (cur == null) return;
            var st = g.Save();
            float prog = 0f;
            if (next != null)
            {
                prog = Math.Min(1f, Math.Max(0f, (now - fadeStart) / (float)fadeMs));
                prog = prog * prog * (3 - 2 * prog);
            }
            if (fx == 1 && next != null)
            {
                // 옆으로 밀기: 지금 사진은 왼쪽으로 나가고 새 사진이 오른쪽에서 들어옴
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.CompositingMode = CompositingMode.SourceCopy;
                int off = (int)Math.Round(b.Width * prog);
                g.DrawImage(cur, new Rectangle(b.X - off, b.Y, cur.Width, cur.Height));
                g.DrawImage(next, new Rectangle(b.X + b.Width - off, b.Y, next.Width, next.Height));
            }
            else if (fx == 2)
            {
                // 천천히 확대: 보여 주는 동안 사진이 조금씩 커지고, 넘어갈 때는 새 사진이 겹치며 나타남
                g.InterpolationMode = InterpolationMode.Bilinear;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.CompositingMode = CompositingMode.SourceCopy;
                DrawZoomed(g, cur, b, ZoomAt(now - shownAt), 1f);
                g.CompositingMode = CompositingMode.SourceOver;
                if (next != null) DrawZoomed(g, next, b, 1f, prog);
            }
            else
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(cur, new Rectangle(b.X, b.Y, cur.Width, cur.Height));
                g.CompositingMode = CompositingMode.SourceOver;
                if (next != null) DrawZoomed(g, next, b, 1f, prog);
            }
            g.Restore(st);
        }

        float ZoomAt(long shownMs)
        {
            float t = Math.Min(1f, Math.Max(0f, shownMs / (float)(intervalMs + FadeMs)));
            return 1f + 0.12f * t;
        }

        // 사진 가운데를 zoom 배로 확대해서 그림 (alpha < 1 이면 투명하게 겹침)
        static void DrawZoomed(Graphics g, Bitmap bmp, Rectangle b, float zoom, float alpha)
        {
            float w = bmp.Width / zoom, h = bmp.Height / zoom;
            var src = new RectangleF((bmp.Width - w) / 2f, (bmp.Height - h) / 2f, w, h);
            var dest = new Rectangle(b.X, b.Y, bmp.Width, bmp.Height);
            if (alpha >= 0.999f) { g.DrawImage(bmp, dest, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel); return; }
            using (var ia = new ImageAttributes())
            {
                ia.SetColorMatrix(new ColorMatrix { Matrix33 = alpha });
                g.DrawImage(bmp, dest, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            }
        }

        /// ← (-1) / → (+1) 키로 사진 넘기기. 처리했으면 true
        public bool Navigate(int dir, long now)
        {
            if (noPhotos || cur == null || target.Width < 4) return false;
            if (Interlocked.CompareExchange(ref loading, 0, 0) != 0) return true;   // 준비 중이면 키만 받고 무시
            int idx = histIdx + dir;
            if (idx < 0) return true;                                              // 더 앞의 사진이 없음
            if (next != null)                                                      // 넘어가는 중이면 바로 끝내고 다음으로
            {
                cur.Dispose(); cur = next; next = null; fadeStart = -1;
            }
            shownAt = now;                                                         // 자동 넘김 시간은 지금부터 다시
            StartLoad(target, idx, true);
            return true;
        }

        /// 그림 확인용: 첫 사진을 바로 준비
        public void LoadNowForTest(Size size)
        {
            target = size;
            cur = LoadAt(0, size);
            if (cur == null) noPhotos = true; else histIdx = 0;
        }

        void StartLoad(Size size, int idx, bool fast)
        {
            Interlocked.Exchange(ref loading, 1);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var bmp = LoadAt(idx, size);
                    if (bmp != null)
                    {
                        pendingIdx = idx; pendingFast = fast;
                        var old = Interlocked.Exchange(ref pending, bmp);
                        if (old != null) old.Dispose();
                    }
                }
                catch { }
                finally { Interlocked.Exchange(ref loading, 0); }
            });
        }

        // 기록의 idx 번째 사진을 그림. 기록 끝을 넘으면 새 사진을 골라 기록에 추가
        Bitmap LoadAt(int idx, Size size)
        {
            if (files == null) files = PhotoLib.Scan(dir, includeSub, rng);
            if (files.Count == 0) { noPhotos = true; return null; }
            string path = null;
            lock (histLock) if (idx < history.Count) path = history[idx];
            if (path != null)
            {
                try { return PhotoLib.Render(path, size, fit); }
                catch { lock (histLock) history.RemoveAt(idx); }      // 그사이 지워진 파일 등: 기록에서 빼고 새 사진으로
            }
            for (int attempt = 0; attempt < Math.Min(files.Count, 10); attempt++)
            {
                if (pos >= files.Count) { pos = 0; PhotoLib.Shuffle(files, rng); }
                path = files[pos++];
                try
                {
                    var bmp = PhotoLib.Render(path, size, fit);
                    lock (histLock)
                    {
                        if (idx > history.Count) idx = history.Count;
                        history.Insert(idx, path);
                    }
                    return bmp;
                }
                catch { /* 읽을 수 없는 파일은 건너뜀 */ }
            }
            return null;
        }

        void DisposeAll()
        {
            if (cur != null) { cur.Dispose(); cur = null; }
            if (next != null) { next.Dispose(); next = null; }
            var p = Interlocked.Exchange(ref pending, null);
            if (p != null) p.Dispose();
            fadeStart = -1;
        }

        public void Dispose() { DisposeAll(); }
    }
}
