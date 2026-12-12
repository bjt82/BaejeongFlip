using System;

namespace BaejeongFlip
{
    // 가벼운 모드: 오래된 PC 에서 끊기지 않도록 사진 연출과 다시 그리는 횟수를 줄임
    static class Perf
    {
        public static volatile bool Light;
        public static void Init(Settings c) { Light = c.LightMode == 1 || (c.LightMode == 0 && c.LightAuto); }

        // 자동 판정: 화면을 한 번 그리는 데 걸린 시간(ms)을 모아서, 평균이 40ms 를 넘으면(초당 25장 미만) 가벼운 모드를 켜고 기억함
        static readonly object gate = new object();
        static int skip = 10, count;
        static double sum;
        static bool decided;
        public static void Sample(double ms, Settings c)
        {
            if (decided || c.LightMode != 0 || Light) return;
            lock (gate)
            {
                if (decided) return;
                if (skip > 0) { skip--; return; }               // 맨 처음 몇 번은 준비 때문에 느릴 수 있어 제외
                sum += ms; count++;
                if (count < 30) return;
                decided = true;
                if (sum / count > 40) { Light = true; Settings.SaveLightAuto(true); }
            }
        }
    }
}
