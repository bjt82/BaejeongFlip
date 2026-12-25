// 사진 배경의 두 가지 새 방식: 콜라주(사진이 겹쳐 쌓임), 플립 타일(바둑판에서 한 칸씩 플립 카드처럼 넘어감).
// 사진이 모자라면(콜라주 3장 미만, 타일 4장 미만) 한 장씩 넘기는 방식으로 자동 전환합니다.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Threading;

namespace BaejeongFlip
{
    static class PhotoFactory
    {
        // style: 0 한 장씩, 1 콜라주, 2 플립 타일
        public static IPhotoShow Create(Settings c)
        {
            int sec = Math.Max(5, c.PhotoSec);
            switch (c.PhotoStyle)
            {
                case 1: return new PhotoCollage(c.PhotoDir, c.PhotoSub, sec, c.PhotoFit, c.PhotoFx);
                case 2: return new PhotoTiles(c.PhotoDir, c.PhotoSub, sec, c.PhotoFit, c.PhotoFx);
                default: return new PhotoShow(c.PhotoDir, c.PhotoSub, c.PhotoFit, sec, c.PhotoFx);
            }
        }
    }

    // 여러 장을 쓰는 방식의 공통 부분: 사진 목록 읽기, 모자랄 때 한 장씩 방식으로 전환
    abstract class MultiPhoto : IPhotoShow
    {
        protected readonly string dir;
        protected readonly bool includeSub;
        protected readonly int fit, fx, minPhotos;
        protected readonly long intervalMs;
        protected readonly Random rng = new Random(Guid.NewGuid().GetHashCode());
        protected int RandNext(int min, int max) { lock (rng) return rng.Next(min, max); }
        protected int RandNext(int max) { lock (rng) return rng.Next(max); }
        protected double RandDouble() { lock (rng) return rng.NextDouble(); }
        protected List<string> files;               // 읽기가 끝나면 채워짐
        protected int pos;
        protected Size target;
        protected PhotoShow fallback;               // 사진이 모자랄 때 쓰는 한 장씩 방식
        int scanState;                              // 0 안 함, 1 읽는 중, 2 끝
        volatile bool noPhotos;

        protected MultiPhoto(string dir, bool includeSub, int sec, int fit, int fx, int minPhotos)
        {
            this.dir = dir; this.includeSub = includeSub; this.fit = fit; this.fx = fx; this.minPhotos = minPhotos;
            intervalMs = Math.Max(5, sec) * 1000L;
        }

        public bool NoPhotos { get { return fallback != null ? fallback.NoPhotos : noPhotos; } }
        public virtual string CurrentPath { get { return fallback != null ? fallback.CurrentPath : null; } }
        public abstract bool HasImage { get; }
        public abstract bool Fading { get; }

        protected void EnsureScan()
        {
            if (Interlocked.CompareExchange(ref scanState, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                List<string> list;
                lock (rng) list = PhotoLib.Scan(dir, includeSub, rng);
                if (list.Count == 0) noPhotos = true;
                else if (list.Count < minPhotos)
                    fallback = new PhotoShow(dir, includeSub, fit, (int)(intervalMs / 1000), fx == 1 || fx == 2 ? fx : 0);
                files = list;
                Interlocked.Exchange(ref scanState, 2);
            });
        }

        protected bool ScanDone { get { return Interlocked.CompareExchange(ref scanState, 2, 2) == 2; } }

        // 다음에 보여 줄 사진 경로 (한 바퀴 돌면 다시 섞음)
        protected string NextPath()
        {
            lock (files)
            {
                if (pos >= files.Count) { pos = 0; lock (rng) PhotoLib.Shuffle(files, rng); }
                return files[pos++];
            }
        }

        readonly Dictionary<string, bool> landscapeCache = new Dictionary<string, bool>();

        // 칸 모양(가로/세로)에 맞는 방향의 사진을 우선 고름. 앞쪽 12장 안에 없으면 그냥 다음 사진
        protected string NextPathFor(bool wantLandscape)
        {
            lock (files)
            {
                if (pos >= files.Count) { pos = 0; lock (rng) PhotoLib.Shuffle(files, rng); }
                int tries = Math.Min(12, files.Count - pos);
                for (int i = 0; i < tries; i++)
                {
                    string cand = files[pos + i];
                    bool land;
                    if (!landscapeCache.TryGetValue(cand, out land)) { land = PhotoLib.IsLandscape(cand); landscapeCache[cand] = land; }
                    if (land == wantLandscape)
                    {
                        files[pos + i] = files[pos]; files[pos] = cand;          // 고른 사진을 지금 차례로 당김
                        return files[pos++];
                    }
                }
                return files[pos++];
            }
        }

        public bool Tick(long now, Size size)
        {
            if (size.Width < 4 || size.Height < 4 || noPhotos) return false;
            EnsureScan();
            if (!ScanDone) return false;
            if (fallback != null) return fallback.Tick(now, size);
            return TickMulti(now, size);
        }

        public void Draw(Graphics g, Rectangle b, long now)
        {
            if (fallback != null) { fallback.Draw(g, b, now); return; }
            DrawMulti(g, b, now);
        }

        public bool Navigate(int dir, long now)
        {
            if (fallback != null) return fallback.Navigate(dir, now);
            return NavigateMulti(now);
        }

        public void LoadNowForTest(Size size)
        {
            target = size;
            files = PhotoLib.Scan(dir, includeSub, rng);
            if (files.Count == 0) { noPhotos = true; return; }
            if (files.Count < minPhotos) { fallback = new PhotoShow(dir, includeSub, fit, (int)(intervalMs / 1000), fx); fallback.LoadNowForTest(size); return; }
            Interlocked.Exchange(ref scanState, 2);
            PrepareSync(size);
        }

        protected abstract bool TickMulti(long now, Size size);
        protected abstract void DrawMulti(Graphics g, Rectangle b, long now);
        protected abstract bool NavigateMulti(long now);
        protected abstract void PrepareSync(Size size);
        protected abstract void DisposeMulti();

        public void Dispose()
        {
            if (fallback != null) fallback.Dispose();
            DisposeMulti();
        }

        protected static float Ease(float t) { t = Math.Min(1f, Math.Max(0f, t)); return t * t * (3 - 2 * t); }
    }

    // ───────────────────────── 콜라주 ─────────────────────────
    // 인화 사진이 계속 쌓입니다. 새 사진은 이미 있는 사진을 완전히 덮지 않고, 빈 곳을 찾아 엇갈리게 얹힙니다.
    // 오래된 사진은 지워지지 않고 아래에 남으며, 장수가 한도를 넘을 때만 가장 아래의 사진부터 치웁니다.
    class PhotoCollage : MultiPhoto
    {
        class Card { public Bitmap Img; public float Cx, Cy; public long Born; }

        readonly List<Card> cards = new List<Card>();          // 아래→위 순서
        readonly Queue<Card> ready = new Queue<Card>();
        int maxCards = 18;                                     // 한꺼번에 쌓아 두는 최대 장수
        int loading, wantInitial;
        long lastAdd;
        volatile bool forceNext;
        const int DropMs = 800;
        bool started;
        long clockNow;

        public PhotoCollage(string dir, bool sub, int sec, int fit, int fx) : base(dir, sub, sec, fit, fx, 3) { }

        public override bool HasImage { get { lock (cards) return cards.Count > 0; } }
        public override bool Fading
        {
            get
            {
                if (fallback != null) return fallback.Fading;
                lock (cards)
                {
                    long now = clockNow;
                    foreach (var c in cards) if (now - c.Born < DropMs + 50) return true;
                }
                return false;
            }
        }

        protected override bool TickMulti(long now, Size size)
        {
            clockNow = now;
            bool changed = false;
            if (size != target) { DisposeMulti(); target = size; started = false; changed = true; }
            if (!started)
            {
                started = true;
                maxCards = Math.Min(Perf.Light ? 8 : 18, Math.Max(Perf.Light ? 4 : 6, files.Count * 2));
                wantInitial = Math.Min(Perf.Light ? 4 : 6, maxCards);   // 처음에는 몇 장을 빠르게 깔아 둠
                lastAdd = now;
            }
            lock (ready)
            {
                while (ready.Count > 0)
                {
                    var c = ready.Dequeue();
                    c.Born = now;
                    lock (cards)
                    {
                        ChoosePlace(c);
                        cards.Add(c);
                        while (cards.Count > maxCards) { var old = cards[0]; cards.RemoveAt(0); if (old.Img != null) old.Img.Dispose(); }
                    }
                    lastAdd = now;
                    changed = true;
                }
            }
            bool due = wantInitial > 0 || forceNext || now - lastAdd >= intervalMs;
            if (due && Interlocked.CompareExchange(ref loading, 1, 0) == 0)
            {
                forceNext = false;
                if (wantInitial > 0) wantInitial--;
                var sz = target; int rot = RandNext(-10, 11);
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        var c = MakeCard(NextPath(), sz, rot);
                        if (c != null) lock (ready) ready.Enqueue(c);
                    }
                    catch { }
                    finally { Interlocked.Exchange(ref loading, 0); }
                });
            }
            return changed;
        }

        // 새 카드 자리 정하기: 화면에서 아직 비어 있는 곳을 가장 많이 채우되,
        // 이미 있는 어떤 사진도 55% 넘게 덮지 않고, 앞선 사진과는 일부 겹치도록(엇갈려 쌓이도록) 고른다
        void ChoosePlace(Card c)
        {
            float W = target.Width, H = target.Height, w = c.Img.Width, h = c.Img.Height;
            const int GX = 32, GY = 18;
            var covered = new bool[GX, GY];
            foreach (var ex in cards)
                MarkCells(covered, GX, GY, ex.Cx - ex.Img.Width / 2f, ex.Cy - ex.Img.Height / 2f, ex.Img.Width, ex.Img.Height, W, H);

            float bestScore = float.MinValue, bx = W / 2f, by = H / 2f;
            for (int k = 0; k < 70; k++)
            {
                float cx = w * 0.30f + (float)RandDouble() * (W - w * 0.60f);
                float cy = h * 0.30f + (float)RandDouble() * (H - h * 0.60f);
                float x0 = cx - w / 2f, y0 = cy - h / 2f;
                float maxCover = 0f, sumCover = 0f;
                foreach (var ex in cards)
                {
                    float ew = ex.Img.Width, eh = ex.Img.Height;
                    float ix = Math.Max(0f, Math.Min(x0 + w, ex.Cx + ew / 2f) - Math.Max(x0, ex.Cx - ew / 2f));
                    float iy = Math.Max(0f, Math.Min(y0 + h, ex.Cy + eh / 2f) - Math.Max(y0, ex.Cy - eh / 2f));
                    float frac = ix * iy / (ew * eh);
                    maxCover = Math.Max(maxCover, frac); sumCover += frac;
                }
                int empty = CountEmpty(covered, GX, GY, x0, y0, w, h, W, H);
                float score = empty * 1.0f - sumCover * 6f + (float)RandDouble() * 3f;
                if (maxCover > 0.55f) score -= 1000f + maxCover * 500f;            // 기존 사진을 거의 덮는 자리는 피함
                else if (cards.Count > 0 && sumCover < 0.04f) score -= 6f;          // 아무것과도 안 겹치면 살짝 감점 (쌓이는 느낌)
                if (score > bestScore) { bestScore = score; bx = cx; by = cy; }
            }
            c.Cx = bx; c.Cy = by;
        }

        static void MarkCells(bool[,] g, int gx, int gy, float x, float y, float w, float h, float W, float H)
        {
            int x1 = (int)Math.Floor(x / W * gx), x2 = (int)Math.Ceiling((x + w) / W * gx) - 1;
            int y1 = (int)Math.Floor(y / H * gy), y2 = (int)Math.Ceiling((y + h) / H * gy) - 1;
            for (int i = Math.Max(0, x1); i <= Math.Min(gx - 1, x2); i++)
                for (int j = Math.Max(0, y1); j <= Math.Min(gy - 1, y2); j++) g[i, j] = true;
        }

        static int CountEmpty(bool[,] g, int gx, int gy, float x, float y, float w, float h, float W, float H)
        {
            int n = 0;
            int x1 = (int)Math.Floor(x / W * gx), x2 = (int)Math.Ceiling((x + w) / W * gx) - 1;
            int y1 = (int)Math.Floor(y / H * gy), y2 = (int)Math.Ceiling((y + h) / H * gy) - 1;
            for (int i = Math.Max(0, x1); i <= Math.Min(gx - 1, x2); i++)
                for (int j = Math.Max(0, y1); j <= Math.Min(gy - 1, y2); j++) if (!g[i, j]) n++;
            return n;
        }

        // 사진 하나를 흰 테두리와 그림자가 있는 인화 사진으로 만들고, 기울여서 미리 그려 둠
        Card MakeCard(string path, Size screen, int angle)
        {
            bool portrait = screen.Height > screen.Width;
            float lk = Perf.Light ? 0.8f : 1f;                    // 가벼운 모드: 카드를 작게 (메모리·그리기 부담 감소)
            int boxW = (int)(screen.Width * (portrait ? 0.58f : 0.32f) * lk), boxH = (int)(screen.Height * (portrait ? 0.24f : 0.40f) * lk);
            using (var photo = PhotoLib.RenderBox(path, new Size(boxW, boxH), false))
            {
                int bd = Math.Max(5, (int)(screen.Width * 0.008f));
                int cw = photo.Width + 2 * bd, ch = photo.Height + 2 * bd + bd;       // 아래쪽 테두리를 조금 더 두껍게
                double rad = Math.Abs(angle) * Math.PI / 180.0;
                int pad = (int)(screen.Width * 0.02f);
                int ow = (int)(cw * Math.Cos(rad) + ch * Math.Sin(rad)) + 2 * pad;
                int oh = (int)(cw * Math.Sin(rad) + ch * Math.Cos(rad)) + 2 * pad;
                var bmp = new Bitmap(ow, oh, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TranslateTransform(ow / 2f, oh / 2f);
                    g.RotateTransform(angle);
                    for (int k = 5; k >= 1; k--)                                       // 부드러운 그림자 (겹친 반투명 사각형)
                        using (var sb = new SolidBrush(Color.FromArgb(18, 0, 0, 0)))
                            g.FillRectangle(sb, -cw / 2f - k * 2 + 4, -ch / 2f - k * 2 + 7, cw + k * 4, ch + k * 4);
                    using (var wb = new SolidBrush(Color.FromArgb(247, 245, 239)))
                        g.FillRectangle(wb, -cw / 2f, -ch / 2f, cw, ch);
                    g.DrawImage(photo, new Rectangle(-cw / 2 + bd, -ch / 2 + bd, photo.Width, photo.Height));
                }
                return new Card { Img = bmp };
            }
        }

        protected override void DrawMulti(Graphics g, Rectangle b, long now)
        {
            clockNow = now;
            using (var br = new LinearGradientBrush(b, Color.FromArgb(34, 36, 42), Color.FromArgb(14, 15, 18), 90f))
                g.FillRectangle(br, b);
            var st = g.Save();
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            lock (cards)
            {
                foreach (var c in cards)
                {
                    if (c.Img == null) continue;
                    float p = Ease((now - c.Born) / (float)DropMs);
                    float sc = 1f + 0.14f * (1f - p);                           // 위에서 떨어지듯 조금 크게 시작
                    float w = c.Img.Width * sc, h = c.Img.Height * sc;
                    float yOff = -(1f - p) * target.Height * 0.05f;
                    var dest = new RectangleF(b.X + c.Cx - w / 2f, b.Y + c.Cy - h / 2f + yOff, w, h);
                    if (p >= 0.999f) g.DrawImage(c.Img, dest);
                    else using (var ia = new ImageAttributes())
                    {
                        ia.SetColorMatrix(new ColorMatrix { Matrix33 = p });
                        g.DrawImage(c.Img, Rectangle.Round(dest), 0, 0, c.Img.Width, c.Img.Height, GraphicsUnit.Pixel, ia);
                    }
                }
            }
            g.Restore(st);
        }

        protected override bool NavigateMulti(long now) { forceNext = true; return true; }

        protected override void PrepareSync(Size size)
        {
            target = size; started = true; lastAdd = 0;
            maxCards = Math.Min(Perf.Light ? 8 : 18, Math.Max(Perf.Light ? 4 : 6, files.Count * 2));
            int n = TestCards > 0 ? TestCards : Math.Min(Perf.Light ? 4 : 6, maxCards);
            var angles = new[] { -7, 5, -3, 6, -5, 8, -9, 4, 9, -6 };
            for (int i = 0; i < n; i++)
            {
                var c = MakeCard(NextPath(), size, angles[i % angles.Length]);
                c.Born = -100000;
                ChoosePlace(c);
                cards.Add(c);
            }
        }

        public static int TestCards;       // 그림 확인용: 쌓아 둘 장수

        protected override void DisposeMulti()
        {
            lock (cards) { foreach (var c in cards) if (c.Img != null) c.Img.Dispose(); cards.Clear(); }
            lock (ready) { while (ready.Count > 0) { var c = ready.Dequeue(); if (c.Img != null) c.Img.Dispose(); } }
        }
    }

    // ───────────────────────── 플립 타일 ─────────────────────────
    // 사진 여러 장이 바둑판처럼 나란히 있고, 한 칸씩 플립 카드가 넘어가듯 새 사진으로 바뀝니다.
    class PhotoTiles : MultiPhoto
    {
        class Tile { public Bitmap Img, Next; public Rectangle R; public long FlipStart = -1; }

        readonly List<Tile> tiles = new List<Tile>();
        readonly Queue<KeyValuePair<int, Bitmap>> ready = new Queue<KeyValuePair<int, Bitmap>>();
        int loading, wantInitial, lastFlipTile = -1, cells = 6, cols = 3, rows = 2;
        long lastFlip;
        volatile bool forceNext;
        const int FlipMs = 900;
        bool started;

        public PhotoTiles(string dir, bool sub, int sec, int fit, int fx) : base(dir, sub, sec, fit, fx, 4) { }

        public override bool HasImage { get { lock (tiles) foreach (var t in tiles) if (t.Img != null || t.Next != null) return true; return false; } }
        public override bool Fading
        {
            get
            {
                if (fallback != null) return fallback.Fading;
                lock (tiles) foreach (var t in tiles) if (t.FlipStart >= 0) return true;
                return false;
            }
        }

        void Layout(Size size)
        {
            bool portrait = size.Height > size.Width;
            if (files.Count >= 6) { cells = 6; cols = portrait ? 2 : 3; rows = portrait ? 3 : 2; }
            else { cells = 4; cols = 2; rows = 2; }
            int gap = Math.Max(4, size.Width / 240);
            int cw = (size.Width - gap * (cols + 1)) / cols, ch = (size.Height - gap * (rows + 1)) / rows;
            lock (tiles)
            {
                foreach (var t in tiles) { if (t.Img != null) t.Img.Dispose(); if (t.Next != null) t.Next.Dispose(); }
                tiles.Clear();
                for (int i = 0; i < cells; i++)
                    tiles.Add(new Tile { R = new Rectangle(gap + (i % cols) * (cw + gap), gap + (i / cols) * (ch + gap), cw, ch) });
            }
        }

        protected override bool TickMulti(long now, Size size)
        {
            bool changed = false;
            if (size != target) { DisposeMulti(); target = size; started = false; changed = true; }
            if (!started) { started = true; Layout(size); wantInitial = cells; lastFlip = now; }
            lock (ready)
            {
                while (ready.Count > 0)
                {
                    var kv = ready.Dequeue();
                    lock (tiles)
                    {
                        var t = tiles[kv.Key];
                        if (t.Next != null) t.Next.Dispose();
                        if (Perf.Light)                                     // 가벼운 모드: 넘어가는 동작 없이 바로 바꿈
                        {
                            if (t.Img != null) t.Img.Dispose();
                            t.Img = kv.Value; t.Next = null; t.FlipStart = -1;
                        }
                        else { t.Next = kv.Value; t.FlipStart = now; }
                    }
                    changed = true;
                }
            }
            lock (tiles)
            {
                foreach (var t in tiles)
                {
                    if (t.FlipStart >= 0 && now - t.FlipStart >= FlipMs)
                    {
                        if (t.Img != null) t.Img.Dispose();
                        t.Img = t.Next; t.Next = null; t.FlipStart = -1; changed = true;
                    }
                }
            }
            bool due = wantInitial > 0 || forceNext || now - lastFlip >= intervalMs;
            if (due && Interlocked.CompareExchange(ref loading, 1, 0) == 0)
            {
                forceNext = false;
                int idx;
                if (wantInitial > 0) { idx = cells - wantInitial; wantInitial--; }
                else
                {
                    do { idx = RandNext(cells); } while (idx == lastFlipTile && cells > 1);
                    lastFlipTile = idx; lastFlip = now;
                }
                var r = tiles[idx].R;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        var bmp = PhotoLib.RenderBox(NextPathFor(r.Width >= r.Height), r.Size, true);
                        lock (ready) ready.Enqueue(new KeyValuePair<int, Bitmap>(idx, bmp));
                    }
                    catch { }
                    finally { Interlocked.Exchange(ref loading, 0); }
                });
            }
            return changed;
        }

        protected override void DrawMulti(Graphics g, Rectangle b, long now)
        {
            using (var bg = new SolidBrush(Color.FromArgb(12, 12, 14))) g.FillRectangle(bg, b);
            var st = g.Save();
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            lock (tiles)
            {
                foreach (var t in tiles)
                {
                    var r = new Rectangle(b.X + t.R.X, b.Y + t.R.Y, t.R.Width, t.R.Height);
                    if (t.FlipStart < 0 || t.Next == null)
                    {
                        if (t.Img != null) g.DrawImage(t.Img, r); else using (var eb = new SolidBrush(Color.FromArgb(26, 27, 31))) g.FillRectangle(eb, r);
                        continue;
                    }
                    float p = Math.Min(1f, Math.Max(0f, (now - t.FlipStart) / (float)FlipMs));
                    DrawFlip(g, t, r, p);
                }
            }
            g.Restore(st);
        }

        // 플립 카드처럼: 윗장이 아래로 접히고, 새 사진의 아랫장이 펼쳐짐
        static void DrawFlip(Graphics g, Tile t, Rectangle r, float p)
        {
            Bitmap oldImg = t.Img, newImg = t.Next;
            HalfDraw(g, newImg, r, true, 1f, 0f);                                      // 뒤에서 기다리는 새 윗장
            HalfDraw(g, oldImg, r, false, 1f, p < 0.5f ? 0f : 0.35f * (1f - (p - 0.5f) * 2f));   // 아직 남은 옛 아랫장
            if (p < 0.5f)
            {
                float u = (p / 0.5f); u = u * u;
                HalfDraw(g, oldImg, r, true, (float)Math.Cos(u * Math.PI / 2), u * 0.55f);        // 접혀 내려가는 옛 윗장
            }
            else
            {
                float u = (p - 0.5f) / 0.5f; u = 1f - (1f - u) * (1f - u);
                HalfDraw(g, newImg, r, false, (float)Math.Sin(u * Math.PI / 2), (1f - u) * 0.45f); // 펼쳐지는 새 아랫장
            }
            using (var sb = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))                       // 접히는 선
                g.FillRectangle(sb, r.X, r.Y + r.Height / 2 - 1, r.Width, 2);
        }

        static void HalfDraw(Graphics g, Bitmap bmp, Rectangle r, bool upper, float scaleY, float shade)
        {
            if (scaleY < 0.01f) return;
            var st = g.Save();
            float hinge = r.Y + r.Height / 2f;
            float hh = r.Height / 2f * Math.Min(1f, scaleY);
            g.SetClip(upper ? new RectangleF(r.X, hinge - hh, r.Width, hh) : new RectangleF(r.X, hinge, r.Width, hh));
            if (scaleY < 0.999f)
            {
                g.TranslateTransform(0, hinge); g.ScaleTransform(1, scaleY); g.TranslateTransform(0, -hinge);
            }
            if (bmp != null) g.DrawImage(bmp, r);
            else using (var eb = new SolidBrush(Color.FromArgb(26, 27, 31))) g.FillRectangle(eb, r);
            if (shade > 0.003f)
                using (var sb = new SolidBrush(Color.FromArgb((int)(Math.Min(1f, shade) * 255), 0, 0, 0)))
                    g.FillRectangle(sb, upper ? new RectangleF(r.X, r.Y, r.Width, r.Height / 2f) : new RectangleF(r.X, hinge, r.Width, r.Height / 2f));
            g.Restore(st);
        }

        protected override bool NavigateMulti(long now) { forceNext = true; return true; }

        protected override void PrepareSync(Size size)
        {
            target = size; started = true; Layout(size); wantInitial = 0;
            foreach (var t in tiles) t.Img = PhotoLib.RenderBox(NextPathFor(t.R.Width >= t.R.Height), t.R.Size, true);
            // 그림 확인용: 한 칸은 넘어가는 중간 장면으로
            if (FlipDemo) { var t0 = tiles[1]; t0.Next = PhotoLib.RenderBox(NextPathFor(t0.R.Width >= t0.R.Height), t0.R.Size, true); t0.FlipStart = 0; }
        }

        public static bool FlipDemo;      // 시험 그림용: 한 칸을 넘어가는 중간으로 그림 (now 를 FlipMs*0.35 로 그릴 때)

        protected override void DisposeMulti()
        {
            lock (tiles)
            {
                foreach (var t in tiles) { if (t.Img != null) t.Img.Dispose(); if (t.Next != null) t.Next.Dispose(); }
                tiles.Clear();
            }
            lock (ready) { while (ready.Count > 0) { var kv = ready.Dequeue(); if (kv.Value != null) kv.Value.Dispose(); } }
        }
    }
}
