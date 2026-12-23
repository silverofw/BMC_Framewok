using System;
using System.Collections.Generic;
using System.Text;

namespace BMC.Core
{

    /// <summary>
    /// 四向等權重最短路。
    ///
    /// 單執行緒遊戲、同一時間只會算一條路，距離／父節點／佇列用靜態緩衝。
    /// 可走與否由呼叫端按格詢問，只探訪實際碰到的格子，不必先鋪整張網。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class AIPathHelper
    {
        static int[] dist;
        static int[] parent;
        static int[] queue;
        static int cap;

        static void Ensure(int n)
        {
            if (cap >= n)
                return;
            cap = n;
            dist = new int[n];
            parent = new int[n];
            queue = new int[n];
        }

        public static string PathToString(List<(int x, int y)> path)
        {
            var sb = new StringBuilder();
            foreach (var point in path)
                sb.Append('(').Append(point.x).Append(", ").Append(point.y).Append(") -> ");
            return sb.ToString().TrimEnd(' ', '-', '>');
        }

        /// <summary>
        /// 回傳步數；找不到任何可走格（連起點都沒有）才是 -1。
        /// 終點被擋或不可達時，改走到「已探訪格裡離終點最近」的那一格，
        /// 點到牆上／樹下才不會整段路作廢。
        /// </summary>
        public static int FindShortestPath(
            (int x, int y) start,
            (int x, int y) end,
            int minX, int minY, int maxX, int maxY,
            Func<int, int, bool> canWalk,
            out List<(int x, int y)> shortestPath)
        {
            int cols = maxY - minY + 1;
            int rows = maxX - minX + 1;
            if (rows <= 0 || cols <= 0)
            {
                shortestPath = null;
                return -1;
            }

            int n = rows * cols;
            Ensure(n);

            int Idx(int x, int y) => (x - minX) * cols + (y - minY);
            bool In(int x, int y) =>
                (uint)(x - minX) < (uint)rows && (uint)(y - minY) < (uint)cols;

            if (!In(start.x, start.y))
            {
                shortestPath = null;
                return -1;
            }

            for (int i = 0; i < n; i++)
            {
                dist[i] = int.MaxValue;
                parent[i] = -1;
            }

            int s = Idx(start.x, start.y);
            dist[s] = 0;
            int qh = 0, qt = 0;
            queue[qt++] = s;

            Span<int> dx = stackalloc int[4];
            Span<int> dy = stackalloc int[4];

            while (qh < qt)
            {
                int cur = queue[qh++];
                int x = minX + cur / cols;
                int y = minY + cur - (x - minX) * cols;
                if (x == end.x && y == end.y)
                    break;

                int ax = end.x - x;
                int ay = end.y - y;
                int sx = ax >= 0 ? 1 : -1;
                int sy = ay >= 0 ? 1 : -1;
                if (Math.Abs(ax) >= Math.Abs(ay))
                {
                    dx[0] = sx; dy[0] = 0;
                    dx[1] = 0; dy[1] = sy;
                    dx[2] = 0; dy[2] = -sy;
                    dx[3] = -sx; dy[3] = 0;
                }
                else
                {
                    dx[0] = 0; dy[0] = sy;
                    dx[1] = sx; dy[1] = 0;
                    dx[2] = -sx; dy[2] = 0;
                    dx[3] = 0; dy[3] = -sy;
                }

                for (int i = 0; i < 4; i++)
                {
                    int nx = x + dx[i];
                    int ny = y + dy[i];
                    if (!In(nx, ny))
                        continue;
                    if (!canWalk(nx, ny))
                        continue;
                    int ni = Idx(nx, ny);
                    int nd = dist[cur] + 1;
                    if (nd >= dist[ni])
                        continue;
                    dist[ni] = nd;
                    parent[ni] = cur;
                    queue[qt++] = ni;
                }
            }

            int goal = -1;
            if (In(end.x, end.y))
            {
                int e = Idx(end.x, end.y);
                if (dist[e] != int.MaxValue)
                    goal = e;
            }

            if (goal < 0)
            {
                int bestManh = int.MaxValue;
                int bestDist = int.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    if (dist[i] == int.MaxValue)
                        continue;
                    int x = minX + i / cols;
                    int y = minY + i - (x - minX) * cols;
                    int manh = Math.Abs(x - end.x) + Math.Abs(y - end.y);
                    if (manh < bestManh || (manh == bestManh && dist[i] < bestDist))
                    {
                        bestManh = manh;
                        bestDist = dist[i];
                        goal = i;
                    }
                }
            }

            if (goal < 0)
            {
                shortestPath = null;
                return -1;
            }

            if (goal == s)
            {
                shortestPath = new List<(int x, int y)>();
                return 0;
            }

            shortestPath = Reconstruct(minX, minY, cols, goal);
            return dist[goal];
        }

        static List<(int x, int y)> Reconstruct(int minX, int minY, int cols, int goal)
        {
            int len = dist[goal];
            var path = new List<(int x, int y)>(len);
            for (int i = 0; i < len; i++)
                path.Add(default);
            int cur = goal;
            for (int i = len - 1; i >= 0; i--)
            {
                int x = minX + cur / cols;
                path[i] = (x, minY + cur - (x - minX) * cols);
                cur = parent[cur];
            }
            return path;
        }
    }
}
