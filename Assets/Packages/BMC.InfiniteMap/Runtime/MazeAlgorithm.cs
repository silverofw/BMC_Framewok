using System;
using System.Collections.Generic;
using BMC.Core;

namespace BMC.InfiniteMap
{
    /// <summary>
    /// 「先放房間、遞迴回溯法鑿迷宮」的共用演算法：不碰 UnityEditor/AssetDatabase，只操作
    /// HashSet&lt;(int,int)&gt;/System.Random，Editor 端(MapGenOfflineTool，離線烘焙舊 city)
    /// 跟 Runtime 端(DynamicDungeonMgr，執行期即時生成新 city)共用同一份實作，修 bug/調整
    /// 手感只要改這裡一個地方。
    /// </summary>
    public static class MazeAlgorithm
    {
        // ==================== 走道幾何(兩軸不對稱) ====================
        //
        // 【南北向與東西向的走道寬度不一樣，這是退讓規則的直接結果】
        // 一格要可走，它的南/西/東/西南/東南都不能是牆 —— **北側不檢查**。所以：
        //     南北向走道(牆在左右)：左右各被吃掉一排  -> 可走 lane = 寬 - 2，最少要 3 格寬
        //     東西向走道(牆在上下)：只有下方被吃掉    -> 可走 lane = 高 - 1，最少只要 2 格高
        // 兩軸都給 3 的話，東西向會白白多一條用不到的 lane。改成 x 用 3、y 用 2，
        // 兩個方向都剛好 1 條 lane，垂直方向的格網因此變密、也少浪費一排地板。
        //
        // 【所以格網是長方形的，節距 x=4 / y=3】任何「假設兩軸相同」的算式都會出錯，
        // 這個檔案裡所有 w/step 都必須明確分軸 —— 這組函式是唯一的來源。

        public static int CorridorX(int corridorWidth) => Math.Max(1, corridorWidth);
        public static int CorridorY(int corridorWidth) => Math.Max(1, corridorWidth - 1);
        public static int StepX(int corridorWidth) => CorridorX(corridorWidth) + 1;
        public static int StepY(int corridorWidth) => CorridorY(corridorWidth) + 1;

        /// <summary>
        /// 地城牆是加工地塊（FLOOR），沒有斜坡。生成時「能不能站」等於「這一格是開放的」。
        /// WallRetreatDirs 是天然地形崖面專用；套在地城會把貼牆一圈當成不能走，
        /// 連通修復會多挖、補牆會多填、怪與道具只能擠在房間中央。
        /// </summary>
        static bool CanStand(HashSet<(int x, int y)> open, (int x, int y) c) => open.Contains(c);

        /// <summary>
        /// 隨機灑落大小不一、彼此至少間隔 1 格的矩形房間，累積面積直到達到 interior 面積的
        /// ratioPercent% 為止(或 maxAttempts 次嘗試用完就停，不硬湊到剛好，避免高比例時卡在
        /// 無窮嘗試)。純粹算出矩形範圍，不碰 `open` 集合——實際「蓋進迷宮」是 StampRoomsIntoMaze
        /// 的事，兩邊分開才不會讓房間跟迷宮的鑿牆邏輯互相干擾。
        /// anchorA/anchorB(連 1 格保護圈)是排除區——傳送墊錨點絕對不能被房間佔走，否則
        /// CarveMazeInterior 從 anchorA 當起點鑿迷宮時，起點本身就會被房間禁區擋住。
        /// </summary>
        /// <param name="originX">格網原點(跟 CarveMazeInterior 用的是同一個，通常是 anchorA)。</param>
        /// <param name="originY">同上。</param>
        /// <param name="corridorWidth">走道寬度，兩軸的實際走道長與節距見 CorridorX/CorridorY/StepX/StepY。</param>
        /// <param name="reserved">已經佔走的房間(例如傳送房)，隨機房不會疊上去。可以傳 null。</param>
        public static List<(int x0, int y0, int x1, int y1)> PlaceRandomRooms(
            int x0, int x1, int y0, int y1, int ratioPercent, int minSize,
            Vec2 anchorA, Vec2 anchorB, System.Random rng,
            int originX, int originY, int corridorWidth,
            List<(int x0, int y0, int x1, int y1)> reserved = null)
        {
            // 【reserved 只用來避讓，不會併進回傳清單】回傳的清單同時是 CarveMazeInterior 的
            // 禁區與 StampRoomsIntoMaze 的加工對象。傳送區**不是房間**(它是一塊直接開掉的
            // 空地，沒有自己的外圈)，混進去會被圍牆開門，白白多一圈牆。
            var rooms = new List<(int x0, int y0, int x1, int y1)>();
            if (ratioPercent <= 0) return rooms;

            long interiorArea = (long)(x1 - x0 + 1) * (y1 - y0 + 1);
            long targetArea = interiorArea * ratioPercent / 100;
            long covered = 0;

            // 【房間要吃整數個格網塊，不能隨機擺】
            //
            // 房間擺在任意座標時，它的牆跟迷宮的牆分屬兩套格線，接在一起就差 1 格 ——
            // 畫面上就是牆面到處出現 1 格的階梯狀缺口(「鋸齒」)。而且錯開的邊界會互相啃：
            // 房間外圈壓在走道上、走道又貼著房間牆，兩邊都損失可走面積。
            //
            // 改成「起點落在格網塊原點、邊長 = k 塊 + (k-1) 條連接帶 = k*step - 1」之後，
            // 房間的外圈剛好落在迷宮本來就有牆的那幾行，整張圖只剩一套格線。
            // 實測(46x46、20% 房間、12 個種子)：長歪的牆從 48% 降到 22%，
            // **可走面積還多了 29%**(657 -> 845 格)，連通性也從 1.1 塊變成 1.0 塊。
            int stepX = StepX(corridorWidth), stepY = StepY(corridorWidth);
            int maxBlocksX = Math.Max(2, (x1 - x0 + 1) / (3 * stepX));
            int maxBlocksY = Math.Max(2, (y1 - y0 + 1) / (3 * stepY));
            const int maxAttempts = 300;

            // 範圍內第一個格網塊原點(FirstLatticeAtOrBefore 可能落在範圍外，往後推一格)
            int FirstOrigin(int lo, int origin, int step)
            {
                int f = FirstLatticeAtOrBefore(lo, origin, step);
                return f < lo ? f + step : f;
            }

            int ox = FirstOrigin(x0, originX, stepX), oy = FirstOrigin(y0, originY, stepY);

            // 【兩軸各自骰的話房間會變成細長條】格網是長方形的(x 節距 4、y 節距 3)，
            // 兩軸獨立骰塊數時，同樣是 2~4 塊，x 得到 7/11/15、y 得到 5/8/11 —— 平均長寬比
            // 差到 1.4 倍，看起來就是「房間怎麼都是長方形」。
            // 改成先骰一個邊長，再各軸取「最接近那個邊長、又剛好是整數塊」的尺寸：
            // 骰 11 -> x 3 塊 = 11、y 4 塊 = 11(正方形)；骰 8 -> 7 x 8。
            int SnapSide(int want, int step)
            {
                int blocks = Math.Max(2, (want + 1 + step / 2) / step);
                return blocks * step - 1;
            }
            int minSide = Math.Max(minSize, Math.Max(2 * stepX, 2 * stepY) - 1);
            int maxSide = Math.Min(maxBlocksX * stepX, maxBlocksY * stepY) - 1;
            if (maxSide < minSide) maxSide = minSide;

            for (int attempt = 0; attempt < maxAttempts && covered < targetArea; attempt++)
            {
                int side = rng.Next(minSide, maxSide + 1);
                int w = SnapSide(side, stepX);
                int h = SnapSide(side, stepY);
                if (w < minSize || h < minSize) continue;

                // 【一定要另外驗 rx1/ry1】C# 的整數除法往零取整，所以擺不下的時候
                // spanX 會是 0 而不是負數，光看 spanX < 0 擋不掉，房間會凸出範圍外。
                int spanX = (x1 - w + 1 - ox) / stepX, spanY = (y1 - h + 1 - oy) / stepY;
                if (spanX < 0 || spanY < 0) continue;

                int rx0 = ox + rng.Next(0, spanX + 1) * stepX;
                int ry0 = oy + rng.Next(0, spanY + 1) * stepY;
                int rx1 = rx0 + w - 1, ry1 = ry0 + h - 1;
                if (rx1 > x1 || ry1 > y1) continue;

                bool coversAnchor =
                    (anchorA.x >= rx0 - 1 && anchorA.x <= rx1 + 1 && anchorA.y >= ry0 - 1 && anchorA.y <= ry1 + 1) ||
                    (anchorB.x >= rx0 - 1 && anchorB.x <= rx1 + 1 && anchorB.y >= ry0 - 1 && anchorB.y <= ry1 + 1);
                if (coversAnchor) continue;

                bool overlaps = false;
                if (reserved != null)
                    foreach (var r in reserved)
                        if (rx0 - 1 <= r.x1 + 1 && rx1 + 1 >= r.x0 - 1 &&
                            ry0 - 1 <= r.y1 + 1 && ry1 + 1 >= r.y0 - 1) { overlaps = true; break; }
                if (overlaps) continue;

                foreach (var r in rooms)
                    if (rx0 - 1 <= r.x1 + 1 && rx1 + 1 >= r.x0 - 1 &&
                        ry0 - 1 <= r.y1 + 1 && ry1 + 1 >= r.y0 - 1) { overlaps = true; break; }
                if (overlaps) continue;

                rooms.Add((rx0, ry0, rx1, ry1));
                covered += (long)w * h;
            }
            return rooms;
        }

        /// <summary>
        /// 傳送房的尺寸與傳送墊在房內的位置(左下角為原點)。
        ///
        /// 【尺寸不再受格網限制】以前寬高只能是 3/7/11：房間外牆沒落在格網牆線上時，
        /// 會跟格網的牆夾出一條 1 格寬的地板 —— 看得到、走不進去。
        /// 現在收尾有 ThickenWalls：走不到的地板會被牆吃掉(而且保證可走區一格不少)，
        /// 那條縫直接變成比較厚的牆。**牆的厚度本來就不必固定是 1。**
        ///
        /// 【墊子放正中間，y 取 2 不取 1】5 寬的正中間是 x=2；4 高沒有正中央那一列，
        /// 1 跟 2 都算中間，但退讓規則吃掉的是**下方**那一排：
        ///   y=1 -> 墊子四周只有 5~6 格站得住，門開哪一側都繞不過去
        ///   y=2 -> 四周 8 格全部可走，四個開門方向都繞得過(實測)
        /// </summary>
        public const int PortalRoomW = 5;
        public const int PortalRoomH = 4;
        public const int PortalPadX = 2;
        public const int PortalPadY = 2;

        /// <summary>
        /// 傳送房：固定 5x4，傳送墊在正中間 (2, 2)。房間位置由傳送墊反推 —— 錨點就是墊子，
        /// 所以房間左下角是 (anchor.x - PortalPadX, anchor.y - PortalPadY)。
        ///
        /// 【位置也要對齊】房間由墊子反推之後，還要把左下角吸附到格網塊原點，
        /// 否則邊長對了、位置沒對，外圈一樣落不到牆線上。
        /// </summary>
        public static (int x0, int y0, int x1, int y1) PortalRoom(Vec2 anchor, int corridorWidth,
            int x0, int x1, int y0, int y1)
        {
            int stepX = StepX(corridorWidth), stepY = StepY(corridorWidth);

            // 【左下角一定要吸附到格網塊原點】錨點是塊的中心，anchor - PortalPadX 不會剛好
            // 落在塊原點上。邊長對了但位置沒對的話，外圈一樣壓進格網塊 —— 邊長與位置兩個
            // 條件都成立，對齊才成立。格網原點就是迷宮範圍的角落 (x0, y0)。
            int rx0 = FirstLatticeAtOrBefore(anchor.x - PortalPadX, x0, stepX);
            int ry0 = FirstLatticeAtOrBefore(anchor.y - PortalPadY, y0, stepY);

            // 貼到邊界就整塊整塊推回來，**不能推成半塊**，推半塊就破壞對齊了
            while (rx0 < x0) rx0 += stepX;
            while (ry0 < y0) ry0 += stepY;
            while (rx0 + PortalRoomW - 1 > x1) rx0 -= stepX;
            while (ry0 + PortalRoomH - 1 > y1) ry0 -= stepY;

            return (rx0, ry0, rx0 + PortalRoomW - 1, ry0 + PortalRoomH - 1);
        }

        /// <summary>傳送墊實際該放的座標 = 房間左下角 + (PortalPadX, PortalPadY)。</summary>
        public static Vec2 PortalPad((int x0, int y0, int x1, int y1) room) =>
            new Vec2(room.x0 + PortalPadX, room.y0 + PortalPadY, 0);


        /// <summary>
        /// 同一層的上樓墊與下樓墊至少要隔這麼遠(曼哈頓距離，格)。
        ///
        /// 【為什麼用曼哈頓距離就夠】要求的是「行走距離」，但錨點必須在迷宮鑿出來之前就決定
        /// (它同時是鑿迷宮的起點)，那時候還沒有路可以量。不過四方向格子地圖上
        /// **行走距離恆 &gt;= 曼哈頓距離**，所以把曼哈頓距離卡在 30 就保證走起來至少 30 格；
        /// 迷宮繞路之後實際通常遠不止。這是保守但可證明的下界，不需要事後驗證。
        /// </summary>
        public const int MinPortalSeparation = 30;

        /// <summary>
        /// 樓層間傳送墊的位置：**隨機，但同一組上下樓一定算出同一格**。
        ///
        /// 【為什麼不能用各樓層自己的 rng】每一層是各自獨立生成的(動態地城甚至是玩家走到才生)，
        /// 兩層之間沒有共用狀態。所以位置改成由 (buildingKey, 轉換編號) 直接雜湊出來 ——
        /// 第 N 層的「上樓墊」跟第 N+1 層的「下樓墊」問的是同一個轉換編號，
        /// 於是不需要任何溝通就必定落在同一格。用 rng 的話兩層會各骰各的，玩家上樓就會
        /// 掉在牆裡。
        ///
        /// 【為什麼回傳格網塊的中心而不是原點】原點是塊的角落，它的西南對角是牆柱交點，
        /// 退讓規則會直接把那一格判成不可站 —— 傳送墊放在那裡，玩家看得到卻踩不上去。
        /// 塊中心的五個受檢方向全部落在塊內，必定可站。
        /// </summary>
        /// <param name="buildingKey">同一棟樓要用同一個值(例如第 1 層的 stageId / baseZoneId)。</param>
        /// <param name="transition">樓層轉換編號：第 N 層與第 N+1 層之間用 N。</param>
        public static Vec2 PortalAnchor(int buildingKey, int transition,
            int x0, int x1, int y0, int y1, int corridorWidth,
            int minSeparation = MinPortalSeparation)
        {
            int wx = CorridorX(corridorWidth), wy = CorridorY(corridorWidth);
            int stepX = wx + 1, stepY = wy + 1;
            int halfX = wx / 2, halfY = wy / 2;

            int nx = Math.Max(1, (x1 - x0 + 1 - wx) / stepX + 1);
            int ny = Math.Max(1, (y1 - y0 + 1 - wy) / stepY + 1);

            Vec2 Center(int bi, int bj) =>
                new Vec2(x0 + bi * stepX + halfX, y0 + bj * stepY + halfY, 0);

            // 【x 與 y 不能共用同一份雜湊】只算一個 h、再用 h / nx 取 y 的話兩軸共用熵，
            // 實測連續幾個樓層會排在同一列上(y 一直是同一個值)，看起來像沒隨機。
            uint Hash(int t, uint salt)
            {
                unchecked
                {
                    uint h = (uint)(buildingKey * 73856093) ^ (uint)(t * 19349663) ^ salt;
                    h ^= h >> 15;
                    h *= 2246822519u;
                    h ^= h >> 13;
                    h *= 3266489917u;
                    h ^= h >> 16;
                    return h;
                }
            }

            // 第一個轉換沒有「前一座」可比，直接雜湊定位
            if (transition <= 0)
                return Center((int)(Hash(transition, 0x9E3779B9u) % (uint)nx),
                              (int)(Hash(transition, 0x85EBCA6Bu) % (uint)ny));

            // 【要跟前一座隔開，所以遞迴問前一個轉換】不能各自獨立亂數：
            // 第 N 層同時擺著 transition N-1(下樓)與 transition N(上樓)兩座墊子，
            // 這兩座就是要拉開的那一對。遞迴深度 = 樓層數，個位數。
            var prev = PortalAnchor(buildingKey, transition - 1, x0, x1, y0, y1, corridorWidth, minSeparation);

            // 把所有候選塊依雜湊排一個確定性的亂序，取第一個夠遠的。
            // 用整表洗牌而不是「從雜湊起點往後掃」，是因為往後掃會固定偏向同一個方向 ——
            // 起點離 prev 近的時候，掃出來的永遠是那一側，看起來像有規律。
            int total = nx * ny;
            var order = new List<int>(total);
            for (int i = 0; i < total; i++) order.Add(i);
            order.Sort((a, b) => Hash(transition, (uint)a * 2654435761u)
                                 .CompareTo(Hash(transition, (uint)b * 2654435761u)));

            // 墊子就站在塊中心(空地以它為中心展開)，直接量塊中心即可。
            Vec2 best = prev;
            int bestDist = -1;
            foreach (int idx in order)
            {
                var p = Center(idx % nx, idx / nx);
                int d = Math.Abs(p.x - prev.x) + Math.Abs(p.y - prev.y);
                if (d >= minSeparation) return p;
                if (d > bestDist) { bestDist = d; best = p; }
            }

            // 整個樓層都塞不下這個距離(樓層太小)。取最遠的那一個，不硬要 ——
            // 硬要的話會回傳一個超出範圍的座標，比「稍微近一點」糟糕得多。
            return best;
        }

        /// <summary>
        /// 依方向鑿開兩個相鄰格網格子之間、厚度 1 的連接帶。
        /// 格網格是 wx x wy 的長方形(見上面的走道幾何)，所以連接帶的長度要看方向：
        /// 左右相鄰時是 1 x wy、上下相鄰時是 wx x 1。
        /// </summary>
        public static void MarkConnector(int fromCx, int fromCy, int toCx, int toCy, int wx, int wy,
            Action<int, int, int, int> markBlockOpen)
        {
            if (toCx > fromCx) markBlockOpen(fromCx + wx, fromCy, fromCx + wx, fromCy + wy - 1);
            else if (toCx < fromCx) markBlockOpen(toCx + wx, fromCy, toCx + wx, fromCy + wy - 1);
            else if (toCy > fromCy) markBlockOpen(fromCx, fromCy + wy, fromCx + wx - 1, fromCy + wy);
            else markBlockOpen(fromCx, toCy + wy, fromCx + wx - 1, toCy + wy);
        }

        /// <summary>
        /// 遞迴回溯法(recursive backtracker)鑿迷宮：格網以 (originX, originY) 為單一原點、格距
        /// StepX/StepY(走道 + 1 格牆，兩軸不一樣長，見檔案上方)。跟隨機 Prim's(每次從所有邊界候選裡
        /// 隨機挑一個)不同——這裡優先延伸「最後鑿開的那一格」，走到死路(四個方向都沒有可鑿的
        /// 新格子)才退回上一格找別的岔路。這樣長出來的通道又長又彎、分支少，兩點之間的唯一路徑
        /// 明顯比隨機 Prim's 繞更多，不會「往那個方向直直走就到了」。
        /// 演算法本身保證回傳的每一格都從原點可達，不需要事後再驗證。
        /// rooms 是房間的矩形範圍(含 1 格保護圈)：這裡直接跳過房間佔用的格子(不當種子、不當
        /// 可鑿目標)，迷宮從一開始就繞著房間走，不會事後才發現路被房間攔死。
        /// 回傳值是「開放(已鑿開)」座標集合；呼叫端對範圍內、不在集合裡的座標補牆。
        /// </summary>
        public static HashSet<(int x, int y)> CarveMazeInterior(
            int x0, int x1, int y0, int y1,
            int originX, int originY,
            int corridorWidth,
            List<(int x0, int y0, int x1, int y1)> rooms,
            System.Random rng)
        {
            int wx = CorridorX(corridorWidth), wy = CorridorY(corridorWidth);
            int stepX = wx + 1, stepY = wy + 1;
            var open = new HashSet<(int x, int y)>();

            bool InAnyRoomProtected(int x, int y)
            {
                foreach (var r in rooms)
                    if (x >= r.x0 - 1 && x <= r.x1 + 1 && y >= r.y0 - 1 && y <= r.y1 + 1)
                        return true;
                return false;
            }

            void MarkBlockOpen(int bx0, int by0, int bx1, int by1)
            {
                for (int x = Math.Max(bx0, x0); x <= Math.Min(bx1, x1); x++)
                    for (int y = Math.Max(by0, y0); y <= Math.Min(by1, y1); y++)
                        if (!InAnyRoomProtected(x, y)) open.Add((x, y));
            }

            // 整個 wx x wy 區塊有沒有踩到房間保護區。
            //
            // 【一定要整塊看，不能只看原點那一格】MarkBlockOpen 是**逐格**過濾的，
            // 所以只要原點沒踩到就接受這個格網格的話，挖出來的會是「被房間啃掉一角的走道」——
            // 走道被啃掉一排就少了它唯一的那條 lane，在移動判定下完全走不過去
            // (見 minPassableWidth)。
            //
            // 【為什麼一直沒被抓到】接受條件的粒度(看一格)跟實際開挖的粒度(看每一格)不一致，
            // 挖出來的窄走道在**幾何上仍然連通**，所以 FloodFillReachable / ForceConnect /
            // RegrowMazeAroundRooms / 最後補牆這四道檢查全部回報正常。
            bool BlockProtected(int bx, int by)
            {
                for (int x = bx; x < bx + wx; x++)
                    for (int y = by; y < by + wy; y++)
                        if (InAnyRoomProtected(x, y)) return true;
                return false;
            }

            var visited = new HashSet<(int cx, int cy)>();
            var stack = new List<(int cx, int cy)>(); // 當堆疊用，尾端當 top

            (int dx, int dy)[] dirs = { (stepX, 0), (-stepX, 0), (0, stepY), (0, -stepY) };
            var neighborBuffer = new List<(int cx, int cy)>(4); // 每一步重複使用，下一次呼叫就會被覆蓋
            List<(int cx, int cy)> UnvisitedNeighbors(int cx, int cy)
            {
                var result = neighborBuffer;
                result.Clear();
                foreach (var (dx, dy) in dirs)
                {
                    int tx = cx + dx, ty = cy + dy;
                    if (tx < x0 || tx + wx - 1 > x1 || ty < y0 || ty + wy - 1 > y1) continue;
                    if (visited.Contains((tx, ty))) continue;
                    if (BlockProtected(tx, ty)) continue;
                    result.Add((tx, ty));
                }
                return result;
            }

            // 【起點塊可能是房間，要另外找】originX/originY 同時是格網原點與起鑿點。
            // 傳送房之後也是房間，如果剛好落在格網原點那一塊，起點就會整塊被 MarkBlockOpen
            // 濾掉、迷宮從一格都沒開的地方開始，整層樓變成空的。
            // 格網原點必須維持不變(其他人靠它算相位)，所以只挪起鑿點。
            int startX = originX, startY = originY;
            if (BlockProtected(startX, startY))
            {
                bool found = false;
                for (int by = originY; by + wy - 1 <= y1 && !found; by += stepY)
                    for (int bx = originX; bx + wx - 1 <= x1 && !found; bx += stepX)
                        if (!BlockProtected(bx, by)) { startX = bx; startY = by; found = true; }
                if (!found) return open;        // 整層都是房間，沒有迷宮可鑿
            }

            visited.Add((startX, startY));
            MarkBlockOpen(startX, startY, startX + wx - 1, startY + wy - 1);
            stack.Add((startX, startY));

            Action<int, int, int, int> markBlockOpen = MarkBlockOpen;
            while (stack.Count > 0)
            {
                var (cx, cy) = stack[stack.Count - 1];
                var neighbors = UnvisitedNeighbors(cx, cy);
                if (neighbors.Count == 0)
                {
                    stack.RemoveAt(stack.Count - 1); // 死路，回溯上一格
                    continue;
                }

                var (ncx, ncy) = neighbors[rng.Next(neighbors.Count)];
                MarkConnector(cx, cy, ncx, ncy, wx, wy, markBlockOpen);
                MarkBlockOpen(ncx, ncy, ncx + wx - 1, ncy + wy - 1);
                visited.Add((ncx, ncy));
                stack.Add((ncx, ncy));
            }

            return open;
        }

        /// <summary>
        /// 把 PlaceRandomRooms 算好的房間蓋進已經跑完的迷宮(open 集合)：房間內部整塊挖空，
        /// 但房間四周緊貼的一圈強制變成牆(即使迷宮原本在那裡鑿出走道也蓋掉)，只留一段
        /// minPassableWidth 格寬的門——房間看起來要像「有牆有門的房間」，不是跟迷宮
        /// 走道融成一片的開放區塊。
        /// 門的位置優先選「這一側外圈本來就有迷宮走道連過來」的地方(逐側掃描既有 open 格)，
        /// 讓門精準對在走道實際接過來的位置——不然走道明明看起來走到房間門口，門卻開在房間
        /// 另一側，玩家會看到「路被牆擋死」的假象(其實只是門開錯邊)。四側都掃不到既有走道時
        /// (房間離主迷宮太遠、四周被切乾淨)，才退回「面向 towardPoint(anchorA)」開門。
        ///
        /// 【這裡不負責把房間接回主網路】以前會從門往 towardPoint 鑿一條保底通道，現在交給
        /// 流程尾端的 ForceWalkableConnect —— 它用玩家真正的移動規則判斷斷開，而且整塊整塊挖、
        /// 對齊格網。這裡只要「圍好牆、開好門、把門外那一排打開」就夠了。
        /// </summary>
        public static void StampRoomsIntoMaze(
            HashSet<(int x, int y)> open,
            List<(int x0, int y0, int x1, int y1)> rooms,
            int x0, int x1, int y0, int y1,
            Vec2 towardPoint,
            int originX, int originY, int corridorWidth,
            int minPassableWidth)
        {
            int latticeStepX = StepX(corridorWidth), latticeStepY = StepY(corridorWidth);
            int latticeOriginX = originX, latticeOriginY = originY;
            int wx = CorridorX(corridorWidth), wy = CorridorY(corridorWidth);
            // 【門寬不能小於 minPassableWidth】移動的退讓規則讓「寬度 W 的通道只有 W-2 條 lane
            // 能走」，2 格寬的門是**完全走不進去**的，不是比較窄。舊版寫死 2，症狀是門看得到、
            // 連通性檢查也過(那是純幾何的 flood fill)，但人擠不過去。
            int doorWidth = minPassableWidth;

            foreach (var r in rooms)
            {
                bool InsideRoom(int x, int y) => x >= r.x0 && x <= r.x1 && y >= r.y0 && y <= r.y1;

                // 房間本身要放得下這麼寬的門，放不下就退回房間邊長(仍然會被上面的下限夾過，
                // 只是不會超出房間)。
                // 掃描階段一律用最大寬度，方向確定之後再依左右/上下調整(見下面)
                int dw = Math.Max(1, Math.Min(doorWidth, Math.Min(r.x1 - r.x0 + 1, r.y1 - r.y0 + 1)));

                // 1) 房間內部整塊挖空
                for (int x = r.x0; x <= r.x1; x++)
                    for (int y = r.y0; y <= r.y1; y++)
                        open.Add((x, y));

                // 2) 決定門開在哪：先掃四側外圈找「本來就有迷宮走道連過來」的位置，
                //    掃到就對齊在那裡；四側都掃不到才退回面向 towardPoint 開門。
                //
                // 門用「起點 + 沿牆方向 + 寬度」表示，不再是兩個定點 —— 定點的寫法把門寬
                // 鎖死在 2，要加寬得改七八處座標運算。
                int doorX = 0, doorY = 0;       // 門的第一格
                int alongDx = 0, alongDy = 0;   // 沿著牆延伸的方向
                int outDx = 0, outDy = 0;       // 由房間往外的方向
                bool foundExisting = false;

                void TryHorizontalSide(int wallY, int dy)
                {
                    if (foundExisting) return;
                    for (int x = r.x0; x <= r.x1 - dw + 1 && !foundExisting; x++)
                    {
                        bool touches = false;
                        for (int i = 0; i < dw && !touches; i++)
                            touches = open.Contains((x + i, wallY));
                        if (!touches) continue;
                        doorX = x; doorY = wallY;
                        alongDx = 1; alongDy = 0;
                        outDx = 0; outDy = dy;
                        foundExisting = true;
                    }
                }
                void TryVerticalSide(int wallX, int dx)
                {
                    if (foundExisting) return;
                    for (int y = r.y0; y <= r.y1 - dw + 1 && !foundExisting; y++)
                    {
                        bool touches = false;
                        for (int i = 0; i < dw && !touches; i++)
                            touches = open.Contains((wallX, y + i));
                        if (!touches) continue;
                        doorX = wallX; doorY = y;
                        alongDx = 0; alongDy = 1;
                        outDx = dx; outDy = 0;
                        foundExisting = true;
                    }
                }

                TryHorizontalSide(r.y0 - 1, -1); // 上側
                TryHorizontalSide(r.y1 + 1, 1);  // 下側
                TryVerticalSide(r.x0 - 1, -1);   // 左側
                TryVerticalSide(r.x1 + 1, 1);    // 右側

                if (!foundExisting)
                {
                    int roomCx = (r.x0 + r.x1) / 2, roomCy = (r.y0 + r.y1) / 2;
                    int dxToTarget = towardPoint.x - roomCx, dyToTarget = towardPoint.y - roomCy;

                    // 【門的位置要對齊格網】房間本身已經吃整數個格網塊(見 PlaceRandomRooms)，
                    // 門如果落在任意座標，開口就跟外面走道的格線差幾格，接起來又是 1 格的階梯。
                    // 這裡把門吸附到房間內部最靠近中心的那個格網塊起點，開口就落在
                    // 「外面本來就會有走道」的那幾行。
                    int Snap(int want, int lo, int hi, int origin, int step)
                    {
                        if (step <= 1) return Math.Min(Math.Max(want, lo), hi);
                        int snapped = FirstLatticeAtOrBefore(want, origin, step);
                        if (snapped < lo) snapped += step;
                        if (snapped > hi) snapped = Math.Min(Math.Max(want, lo), hi);
                        return snapped;
                    }

                    if (Math.Abs(dxToTarget) >= Math.Abs(dyToTarget))
                    {
                        doorX = dxToTarget >= 0 ? r.x1 + 1 : r.x0 - 1;
                        doorY = Snap(roomCy, r.y0, r.y1 - dw + 1, originY, latticeStepY);
                        alongDx = 0; alongDy = 1;
                        outDx = dxToTarget >= 0 ? 1 : -1; outDy = 0;
                    }
                    else
                    {
                        doorY = dyToTarget >= 0 ? r.y1 + 1 : r.y0 - 1;
                        doorX = Snap(roomCx, r.x0, r.x1 - dw + 1, originX, latticeStepX);
                        alongDx = 1; alongDy = 0;
                        outDx = 0; outDy = dyToTarget >= 0 ? 1 : -1;
                    }
                }

                // 【左右開的門可以少一格】退讓規則檢查的是南/西/東/西南/東南 —— **不含北**。
                // 左右開的門是垂直排列的，上面那格的南邊就是下面那格(門自己)，所以 2 格就有
                // 可走的 lane；上下開的門是水平排列，左右兩側都是牆，非 3 格不可。
                // 實測：門寬 2 時上/下 0 格與 2 格可走(都進不去)，左/右各有 4 格可走。
                if (alongDy != 0) dw = Math.Max(1, Math.Min(dw - 1, r.y1 - r.y0 + 1));

                // 3) 房間外圈變牆，而且**補到格網牆線為止**，只留門的通道。
                //
                // 【為什麼不是緊貼一圈就好】房間尺寸不見得跟格網對得上(格網每 step 格一循環，
                // 房間邊長不是 step 的倍數時就對不上)。只圍一圈的話，房間外牆跟格網的牆之間會
                // 剩下一兩格沒用的地板 —— ThickenWalls 事後會把它吃掉，但那是**只吃有縫的那一側**，
                // 結果是牆左邊 1 格厚、右邊 3 格厚，房間看起來歪七扭八。
                // 直接補到格網線就四面一致：內部維持指定尺寸，外框是對齊格網的方塊。
                int bx0 = LineAtOrBefore(r.x0 - 1, latticeOriginX, latticeStepX, wx);
                int bx1 = LineAtOrAfter(r.x1 + 1, latticeOriginX, latticeStepX, wx);
                int by0 = LineAtOrBefore(r.y0 - 1, latticeOriginY, latticeStepY, wy);
                int by1 = LineAtOrAfter(r.y1 + 1, latticeOriginY, latticeStepY, wy);

                // 門要跟著加厚的牆一起變成一條通道，不然厚牆會把門封死
                bool InDoorTunnel(int px, int py)
                {
                    if (outDx != 0)
                    {
                        if (py < doorY || py >= doorY + dw) return false;
                        return outDx > 0 ? px >= doorX && px <= bx1 : px <= doorX && px >= bx0;
                    }
                    if (px < doorX || px >= doorX + dw) return false;
                    return outDy > 0 ? py >= doorY && py <= by1 : py <= doorY && py >= by0;
                }

                for (int x = bx0; x <= bx1; x++)
                for (int y = by0; y <= by1; y++)
                {
                    if (InsideRoom(x, y)) continue;
                    if (x < x0 || x > x1 || y < y0 || y > y1) continue;

                    if (InDoorTunnel(x, y)) open.Add((x, y));
                    else open.Remove((x, y));
                }

                // 4) 通道口外那一整排也要打開。
                //
                // 【不能只開中間那一格】門的中央格能不能走，取決於它的西南/東南也是地板；
                // 外面只開一格的話那兩個對角是牆，門中央照樣走不過去 —— 門開了等於沒開。
                for (int i = 0; i < dw; i++)
                {
                    int ex = outDx > 0 ? bx1 + 1 : (outDx < 0 ? bx0 - 1 : doorX + alongDx * i);
                    int ey = outDy > 0 ? by1 + 1 : (outDy < 0 ? by0 - 1 : doorY + alongDy * i);
                    if (outDx != 0) ey = doorY + alongDy * i;
                    if (outDy != 0) ex = doorX + alongDx * i;
                    open.Add((ex, ey));
                }

                // 【不再從門往外鑿保底通道】那段原本是「房間被封死時的唯一保障」，
                // 但流程尾端的 ForceWalkableConnect 已經用**玩家真正的移動規則**在做同一件事，
                // 而且是整塊整塊挖、對齊格網。留著只有壞處：它沿任意路徑蓋一小片方塊，壓在格網塊
                // 邊界時只挖到一半，留下 1 格寬的死路(退讓規則下根本走不過去)跟開闊處中央的
                // 孤立牆柱 —— 畫面上就是突兀的「挖牆」。
                // 實測(46x46、20% 房間、12 個種子)：刪掉之後連通性一樣是 1 塊、可走格 845 -> 844。

            }
        }

        private static readonly (int dx, int dy)[] Steps4 = { (0, 1), (0, -1), (1, 0), (-1, 0) };

        /// <summary>
        /// 依地城可站格（開放格，無斜坡退讓）標上連通分量編號，回傳分量數，
        /// largest 是最大那一塊的編號。
        /// </summary>
        private static int LabelWalkable(HashSet<(int x, int y)> open, int x0, int x1, int y0, int y1,
            Dictionary<(int x, int y), int> label, out int largest)
        {
            bool Walkable((int x, int y) c) => CanStand(open, c);

            label.Clear();
            largest = -1;
            int best = 0, comps = 0;

            foreach (var s in open)
            {
                if (label.ContainsKey(s) || !Walkable(s)) continue;
                int id = comps++;
                int n = 0;
                var q = new Queue<(int x, int y)>();
                q.Enqueue(s); label[s] = id;
                while (q.Count > 0)
                {
                    var c = q.Dequeue();
                    n++;
                    foreach (var (dx, dy) in Steps4)
                    {
                        var p = (c.x + dx, c.y + dy);
                        if (label.ContainsKey(p) || !open.Contains(p) || !Walkable(p)) continue;
                        label[p] = id;
                        q.Enqueue(p);
                    }
                }
                if (n > best) { best = n; largest = id; }
            }
            return comps;
        }

        /// <summary>
        /// 把「玩家走不到的」分區用一條同寬的通道接回主網路，直到整層樓只剩一塊。
        ///
        /// 【為什麼需要它】這個檔案裡原有的連通性修復(ForceConnect / RegrowMazeAroundRooms /
        /// 最後補牆)全部用**幾何**連通性，看不到退讓規則造成的斷裂 —— 實測烘出來的迷宮層
        /// 幾何上 100% 連通，套上規則後卻碎成 8~11 塊。成因不只一種(房間外圈啃掉走道、
        /// 門的出口接不上、格網對不齊…)，一個一個補很難補完；改成「用正確的度量直接修」。
        ///
        /// 【為什麼「挖」是安全的、不會像補牆那樣連鎖崩塌】退讓規則只看鄰居是不是牆，
        /// 所以**把格子挖開只會讓可走區變大，不可能讓原本可走的格子變得不可走**(單調性)。
        /// 反過來補牆會：補完之後原本可走的鄰格變成貼牆、又走不到，一路吃到整層樓消失。
        /// 這就是這裡選擇挖通而不是封死的原因。
        ///
        /// 實測(46x46 + 20% 房間、走道寬 3、12 個種子)：不修復平均 4.2 塊、最大塊只佔 42%；
        /// 加上這一步之後 12/12 全部只剩 1 塊，可走率 58%。
        /// </summary>
        public static void ForceWalkableConnect(HashSet<(int x, int y)> open,
            int x0, int x1, int y0, int y1, int corridorWidth,
            int originX, int originY, int maxIter = 24)
        {
            // 【先試沿格網接，接不到才退回任意路徑】任意路徑是沿著 BFS 路徑逐格蓋出來的，
            // 一定接得通，但它會把格網塊挖掉一半、剩下的殘牆就是畫面上 1 格的階梯狀鋸齒
            // (實測一層樓會留下 24 群這種殘牆)。沿格網接則整塊整塊開，接完仍然是規則的直角，
            // 只是偶爾繞不過去。所以順序是「先漂亮的，不行才保證的」。
            ForceWalkableConnectLattice(open, x0, x1, y0, y1, corridorWidth, originX, originY, maxIter);
            ForceWalkableConnectAnyPath(open, x0, x1, y0, y1, corridorWidth, originX, originY, maxIter);
        }

        /// <summary>沿格網塊接：整塊 + 連接帶一起開，接完仍然對齊格網。接不通就放著，交給後面那道。</summary>
        private static void ForceWalkableConnectLattice(HashSet<(int x, int y)> open,
            int x0, int x1, int y0, int y1, int corridorWidth, int originX, int originY, int maxIter)
        {
            int wx = CorridorX(corridorWidth), wy = CorridorY(corridorWidth);
            int stepX = wx + 1, stepY = wy + 1;
            var label = new Dictionary<(int x, int y), int>();

            var blocks = new List<(int x, int y)>();
            for (int bx = FirstLatticeAtOrBefore(x0, originX, stepX); bx + wx - 1 <= x1; bx += stepX)
            {
                if (bx < x0) continue;
                for (int by = FirstLatticeAtOrBefore(y0, originY, stepY); by + wy - 1 <= y1; by += stepY)
                {
                    if (by < y0) continue;
                    blocks.Add((bx, by));
                }
            }
            var blockSet = new HashSet<(int x, int y)>(blocks);

            void OpenRect(int ax, int ay, int bx2, int by2)
            {
                for (int x = Math.Max(ax, x0); x <= Math.Min(bx2, x1); x++)
                    for (int y = Math.Max(ay, y0); y <= Math.Min(by2, y1); y++)
                        open.Add((x, y));
            }
            void OpenBlock((int x, int y) b) => OpenRect(b.x, b.y, b.x + wx - 1, b.y + wy - 1);
            void OpenConnector((int x, int y) a, (int x, int y) b)
            {
                if (b.x > a.x) OpenRect(a.x + wx, a.y, a.x + wx, a.y + wy - 1);
                else if (b.x < a.x) OpenRect(b.x + wx, a.y, b.x + wx, a.y + wy - 1);
                else if (b.y > a.y) OpenRect(a.x, a.y + wy, a.x + wx - 1, a.y + wy);
                else OpenRect(a.x, b.y + wy, a.x + wx - 1, b.y + wy);
            }

            for (int iter = 0; iter < maxIter; iter++)
            {
                int comps = LabelWalkable(open, x0, x1, y0, y1, label, out int largest);
                if (comps <= 1) return;

                // 每個格網塊涵蓋到哪些分量
                HashSet<int> LabelsIn((int x, int y) b)
                {
                    var set = new HashSet<int>();
                    for (int x = b.x; x < b.x + wx; x++)
                        for (int y = b.y; y < b.y + wy; y++)
                            if (label.TryGetValue((x, y), out int lb)) set.Add(lb);
                    return set;
                }

                var prev = new Dictionary<(int x, int y), (int x, int y)>();
                var q = new Queue<(int x, int y)>();
                foreach (var b in blocks)
                {
                    if (!LabelsIn(b).Contains(largest)) continue;
                    prev[b] = b;
                    q.Enqueue(b);
                }
                if (q.Count == 0) return;

                bool found = false;
                (int x, int y) target = default;
                while (q.Count > 0 && !found)
                {
                    var b = q.Dequeue();
                    var labs = LabelsIn(b);
                    if (labs.Count > 0 && !labs.Contains(largest)) { target = b; found = true; break; }
                    foreach (var (dx, dy) in Steps4)
                    {
                        var n = (b.x + dx * stepX, b.y + dy * stepY);
                        if (!blockSet.Contains(n) || prev.ContainsKey(n)) continue;
                        prev[n] = b;
                        q.Enqueue(n);
                    }
                }
                if (!found) return;

                var p = target;
                OpenBlock(p);
                while (!prev[p].Equals(p))
                {
                    var back = prev[p];
                    OpenConnector(back, p);
                    OpenBlock(back);
                    p = back;
                }
            }
        }

        /// <summary>
        /// 最後手段：路徑在**格子空間**用穿牆 BFS 找(所以一定接得通)，但挖的時候
        /// **整個格網塊一起挖**，不是沿路蓋一小片方塊。
        ///
        /// 【為什麼不能沿路蓋一小片方塊】那樣壓在塊邊界時只會挖到塊的一部分，留下
        /// 「只挖到一小角的塊」= 1 格寬的直線(退讓規則下完全走不過去)，或「差一格就整塊」=
        /// 開闊處中央一顆孤立牆柱。實測一層樓留下 5 塊這種殘料，畫面上就是突兀的怪路徑。
        /// 改成整塊挖之後，接得通這件事不變，產出仍然對齊格網。
        /// </summary>
        private static void ForceWalkableConnectAnyPath(HashSet<(int x, int y)> open,
            int x0, int x1, int y0, int y1, int corridorWidth, int originX, int originY, int maxIter)
        {
            int wx = CorridorX(corridorWidth), wy = CorridorY(corridorWidth);
            var label = new Dictionary<(int x, int y), int>();

            for (int iter = 0; iter < maxIter; iter++)
            {
                int comps = LabelWalkable(open, x0, x1, y0, y1, label, out int largest);
                if (comps <= 1) return;

                // 從最大那一塊出發，**穿牆**做 BFS 找最近的其他塊 —— 穿牆是故意的，
                // 我們要找的就是「該打通哪裡」。
                var prev = new Dictionary<(int x, int y), (int x, int y)>();
                var q = new Queue<(int x, int y)>();
                foreach (var kv in label)
                {
                    if (kv.Value != largest) continue;
                    prev[kv.Key] = kv.Key;
                    q.Enqueue(kv.Key);
                }

                bool found = false;
                (int x, int y) target = default;
                while (q.Count > 0 && !found)
                {
                    var c = q.Dequeue();
                    if (label.TryGetValue(c, out int lb) && lb != largest)
                    {
                        target = c;
                        found = true;
                        break;
                    }
                    foreach (var (dx, dy) in Steps4)
                    {
                        var n = (c.x + dx, c.y + dy);
                        if (n.Item1 < x0 || n.Item1 > x1 || n.Item2 < y0 || n.Item2 > y1) continue;
                        if (prev.ContainsKey(n)) continue;
                        prev[n] = c;
                        q.Enqueue(n);
                    }
                }
                if (!found) return;                 // 接不到就別再試，交給 ReportWalkability 報出來

                int stepX = wx + 1, stepY = wy + 1;
                (int x, int y) BlockOf((int x, int y) c) =>
                    (FirstLatticeAtOrBefore(c.x, originX, stepX), FirstLatticeAtOrBefore(c.y, originY, stepY));
                void OpenRect2(int ax, int ay, int bx2, int by2)
                {
                    for (int cx = Math.Max(ax, x0); cx <= Math.Min(bx2, x1); cx++)
                        for (int cy = Math.Max(ay, y0); cy <= Math.Min(by2, y1); cy++)
                            open.Add((cx, cy));
                }

                var p = target;
                var prevBlock = BlockOf(p);
                OpenRect2(prevBlock.x, prevBlock.y, prevBlock.x + wx - 1, prevBlock.y + wy - 1);
                while (true)
                {
                    var back = prev[p];
                    if (back.Equals(p)) break;

                    var b = BlockOf(back);
                    if (b.x != prevBlock.x || b.y != prevBlock.y)
                    {
                        // 換塊了：把兩塊之間那條連接帶也打開，不然整塊挖出來會彼此不相連
                        if (b.x > prevBlock.x) OpenRect2(prevBlock.x + wx, prevBlock.y, prevBlock.x + wx, prevBlock.y + wy - 1);
                        else if (b.x < prevBlock.x) OpenRect2(b.x + wx, b.y, b.x + wx, b.y + wy - 1);
                        else if (b.y > prevBlock.y) OpenRect2(prevBlock.x, prevBlock.y + wy, prevBlock.x + wx - 1, prevBlock.y + wy);
                        else OpenRect2(b.x, b.y + wy, b.x + wx - 1, b.y + wy);

                        OpenRect2(b.x, b.y, b.x + wx - 1, b.y + wy - 1);
                        prevBlock = b;
                    }
                    p = back;
                }
            }
        }

        /// <summary>
        /// 把「玩家永遠碰不到」的開放格填成牆，回傳填了幾格。**在所有連通性處理之後才呼叫。**
        ///
        /// 【為什麼不能無條件填掉所有不可通行的格子】那會連鎖崩塌：南北向走道只有中間那條
        /// lane 可走，左右兩行都是「不可通行」；填掉之後中間那格的東西兩側變成牆 -> 它也
        /// 不可通行 -> 再填 -> 整條走道消失。實測開放格裡有六成是這種「貼著可走 lane 的邊緣」，
        /// 它們必須留著。
        ///
        /// 【這裡的界線可以證明安全】只填「8 鄰之內沒有任何可走格」的開放格。
        /// 退讓規則檢查的五個方向(南/西/東/西南/東南)全都在 8 鄰之內，所以被填的格子
        /// **不可能是任何可走格的受檢鄰居** —— 主可走區在結構上不受影響，不需要反覆驗算。
        ///
        /// 實測一層樓會填掉 30~45 格、分成 2~3 團(每團 7~25 格)，就是玩家看得到卻永遠走不到的
        /// 那幾塊「奇怪挖洞」。填掉之後地圖看起來是有意設計的，而不是挖壞的。
        /// </summary>
        /// <param name="keepFrom">一定要保留的基準點(傳送墊)。以它所屬的可走區當主區。</param>
        public static int FillUnreachable(HashSet<(int x, int y)> open, int x0, int x1, int y0, int y1,
            Vec2 keepFrom)
        {
            var label = new Dictionary<(int x, int y), int>();
            int comps = LabelWalkable(open, x0, x1, y0, y1, label, out int largest);
            if (comps == 0) return 0;

            // 【以傳送墊所屬的區塊當主區，不是「最大的那塊」】萬一 ForceWalkableConnect 沒接成功、
            // 墊子落在某個小區塊裡，用最大塊當基準會把**墊子那一帶整個填掉** —— 玩家一進來就
            // 站在牆裡。以墊子為基準的話最壞情況只是「填得比較少」，不會把入口封死。
            int main = label.TryGetValue((keepFrom.x, keepFrom.y), out int lb) ? lb : largest;

            // 主可走區 + 它的 8 鄰(邊緣格)都要保留
            var keep = new HashSet<(int x, int y)>();
            foreach (var kv in label)
            {
                if (kv.Value != main) continue;
                keep.Add(kv.Key);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                        keep.Add((kv.Key.x + dx, kv.Key.y + dy));
            }

            var doomed = new List<(int x, int y)>();
            foreach (var c in open)
                if (!keep.Contains(c)) doomed.Add(c);

            foreach (var c in doomed) open.Remove(c);
            return doomed.Count;
        }

        /// <summary>
        /// 把「四周八格全開、只剩自己一格」的孤立牆柱挖掉，回傳挖了幾格。
        ///
        /// 【為什麼需要它】FillUnreachable 只動得了開放格，處理不了牆。房間外圈跟格網對不齊時，
        /// 會在開闊處留下單獨一顆牆 —— 那是視覺雜訊，而且會讓它周圍八格全部變成不可走
        /// (退讓規則)，在一片開闊地中間挖出一個看不出原因的死角。
        ///
        /// 【挖是安全的】退讓規則只看「鄰居是不是牆」，所以**把格子挖開只會讓可走區變大**，
        /// 不可能讓原本可走的格子變不可走(單調性)。而且條件是八鄰全開，代表那一帶本來就
        /// 繞得過去，挖掉不會改變連通關係，只是把突起磨平。
        ///
        /// 【為什麼限定「八鄰全開」】迷宮裡沒被鑿開的格網塊是一整團實心牆，那是正常地形，
        /// 不能碰。只有真正孤零零的一格才是雜訊。
        /// </summary>
        public static int RemoveLonePillars(HashSet<(int x, int y)> open, int x0, int x1, int y0, int y1)
        {
            var lone = new List<(int x, int y)>();
            for (int x = x0; x <= x1; x++)
            for (int y = y0; y <= y1; y++)
            {
                if (open.Contains((x, y))) continue;          // 自己不是牆
                bool allOpen = true;
                for (int dx = -1; dx <= 1 && allOpen; dx++)
                    for (int dy = -1; dy <= 1 && allOpen; dy++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        int nx = x + dx, ny = y + dy;
                        if (nx < x0 || nx > x1 || ny < y0 || ny > y1) { allOpen = false; break; }
                        if (!open.Contains((nx, ny))) allOpen = false;
                    }
                if (allOpen) lone.Add((x, y));
            }
            foreach (var c in lone) open.Add(c);
            return lone.Count;
        }

        /// <summary>
        /// 把「有地板但走不到」的格子填成牆，**但保證可走區一格都不少**。回傳填了幾格。
        /// 效果等於「牆自動加厚，吃掉那些沒用的地板」。
        ///
        /// 【為什麼可以這樣做】牆的厚度不必固定是 1。迷宮的格網是「走道 + 1 格牆」的循環，
        /// 房間的外牆如果沒剛好落在牆線上，就會跟格網的牆夾出一條 1 格寬的地板 ——
        /// 那一格看得到、走不進去，是純粹的視覺瑕疵。與其強迫房間尺寸去配合格網
        /// (那會把尺寸鎖死在 3/7/11)，不如讓牆長胖一點把它吃掉。
        ///
        /// 【判斷方式：逐格試填 + 驗證】對每個「非可走的地板格」試著變成牆，只有在
        /// **沒有任何原本可走的格子因此失效**時才真的填。退讓規則只看 8 鄰，所以受影響的
        /// 一定在這一格的 8 鄰之內，檢查成本是常數。
        ///
        /// 這也是為什麼不能無條件全填：南北向走道左右兩行都是「走不到」，但填掉會讓中間那條
        /// lane 失效 —— 這裡的驗證正好會擋下那種情況，自動保留該留的邊緣。
        ///
        /// 【要重複跑到沒東西可填】填掉一格之後，原本被它擋住而「不能填」的鄰格可能就能填了。
        /// </summary>
        public static int ThickenWalls(HashSet<(int x, int y)> open, int x0, int x1, int y0, int y1)
        {
            bool Walkable((int x, int y) c) => CanStand(open, c);

            var keep = new HashSet<(int x, int y)>();
            foreach (var c in open)
                if (Walkable(c)) keep.Add(c);

            int filled = 0;
            bool changed = true;
            while (changed)
            {
                changed = false;
                var candidates = new List<(int x, int y)>();
                foreach (var c in open)
                    if (!keep.Contains(c)) candidates.Add(c);

                foreach (var c in candidates)
                {
                    if (!open.Contains(c)) continue;
                    open.Remove(c);

                    bool broke = false;
                    for (int dx = -1; dx <= 1 && !broke; dx++)
                        for (int dy = -1; dy <= 1 && !broke; dy++)
                        {
                            var n = (c.x + dx, c.y + dy);
                            if (keep.Contains(n) && !Walkable(n)) broke = true;
                        }

                    if (broke) open.Add(c);
                    else { filled++; changed = true; }
                }
            }
            return filled;
        }

        /// <summary>
        /// 用**玩家真正的移動規則**檢查一層樓的連通性，破碎就回報。
        ///
        /// 【為什麼非有這個不可】這個檔案裡其他所有驗證(FloodFillReachable、ForceConnect、
        /// RegrowMazeAroundRooms、最後補牆那一輪)都是**純幾何**的連通性 —— 只問「這一格是不是
        /// 開放的」。但玩家還要受退讓規則約束：貼著牆的格子站不上去(見 MapHelper.WallRetreatDirs)。
        /// 兩者的差距不是小數點：實測烘出來的 city 迷宮層，幾何上 100% 連通，
        /// 套上退讓規則之後只剩 51% 可走、而且碎成 8~11 塊。
        ///
        /// 三層修復機制全都回報「沒問題」，因為它們看的是幾何 —— 這個盲點就是這種 bug
        /// 一路出貨到玩家走進去卡住才被發現的原因。所以這裡不修、只**看得見**：
        /// 生成完印一行，破碎就是 Warning。
        ///
        /// 【為什麼不順手自動修】把「走不到的格子補成牆」會連鎖崩塌：補牆之後原本可走的鄰格
        /// 又變成貼牆、又走不到，一路吃到整層樓消失。真正的修法是讓通道夠寬、門夠寬，
        /// 那是生成參數的事，不是事後補救。
        /// </summary>
        public static void ReportWalkability(string label, HashSet<(int x, int y)> open,
            int x0, int x1, int y0, int y1)
        {
            bool Blocked((int x, int y) c) => !CanStand(open, c);

            var walk = new HashSet<(int x, int y)>();
            foreach (var c in open)
                if (!Blocked(c)) walk.Add(c);

            int biggest = 0, comps = 0;
            var seen = new HashSet<(int x, int y)>();
            foreach (var s in walk)
            {
                if (seen.Contains(s)) continue;
                comps++;
                int n = 0;
                var q = new Queue<(int x, int y)>();
                q.Enqueue(s); seen.Add(s);
                while (q.Count > 0)
                {
                    var (cx, cy) = q.Dequeue();
                    n++;
                    foreach (var (dx, dy) in Steps4)
                    {
                        var p = (cx + dx, cy + dy);
                        if (walk.Contains(p) && seen.Add(p)) q.Enqueue(p);
                    }
                }
                if (n > biggest) biggest = n;
            }

            int openCount = open.Count;
            string Summary() => $"[Maze] {label} 開放 {openCount} 格，" +
                         $"可走 {walk.Count} 格({(openCount > 0 ? 100 * walk.Count / openCount : 0)}%)，" +
                         $"分成 {comps} 塊，最大一塊 {biggest} 格";

            if (comps > 1)
                Log.Error(Summary() + " —— **玩家走不到其中一部分**。通道或門太窄，" +
                                "或房間外圈把走道切斷了(見 StampRoomsIntoMaze)。");
            else
                Log.Verbose(Summary());
        }

        /// <summary>
        /// 不大於 v 的最後一條格網牆線。**兩軸要分開呼叫**：x 軸傳 (StepX, CorridorX)、
        /// y 軸傳 (StepY, CorridorY)，格網是長方形的(見檔案上方的走道幾何)。
        /// </summary>
        /// <param name="corridorLen">這一軸的走道長度，也就是牆線的相位。</param>
        public static int LineAtOrBefore(int v, int origin, int step, int corridorLen)
        {
            int phase = ((v - origin - corridorLen) % step + step) % step;
            return v - phase;
        }

        /// <summary>不小於 v 的第一條格網牆線。</summary>
        public static int LineAtOrAfter(int v, int origin, int step, int corridorLen)
        {
            int line = LineAtOrBefore(v, origin, step, corridorLen);
            return line < v ? line + step : line;
        }

        /// <summary>算格網在 [lo, hi] 範圍內、跟 origin 差距是 step 倍數的第一個座標(可能要往回推，
        /// origin 不一定落在範圍內)。</summary>
        public static int FirstLatticeAtOrBefore(int lo, int origin, int step)
        {
            int offset = ((lo - origin) % step + step) % step;
            return lo - offset;
        }

        /// <summary>
        /// 房間鑿牆(StampRoomsIntoMaze)可能把原本迷宮的某段走道從主網路切斷，變成表面上還開著、
        /// 實際上走不到的孤島。與其直接補牆浪費掉，這裡用跟 CarveMazeInterior 同一套洪水式生長樹，
        /// 改成「從目前所有已連通(reachable)的格網格子」一起當種子往外長，嘗試繞過房間硬牆走別條
        /// 路線把孤島接回主網路——房間的矩形+外圍一圈整個當禁區，絕不鑿穿(不會重新打通房間牆)。
        /// 真的被房間四面包死、怎麼繞都繞不出去的孤島，繞完之後依然連不上，呼叫端最後那次
        /// flood fill 判定不可達時就照舊補牆，這是唯一的退路，不是常態。
        /// </summary>
        public static void RegrowMazeAroundRooms(
            HashSet<(int x, int y)> open,
            HashSet<(int x, int y)> reachable,
            List<(int x0, int y0, int x1, int y1)> rooms,
            int x0, int x1, int y0, int y1,
            int originX, int originY,
            int corridorWidth,
            System.Random rng)
        {
            int wx = CorridorX(corridorWidth), wy = CorridorY(corridorWidth);
            int stepX = wx + 1, stepY = wy + 1;

            // 房間與保護邊界在這次生長期間固定。先標記地圖內的格子，避免每次開挖都逐房間比對。
            // 格網起點可能在地圖外一小段；那部分與超大型範圍沿用矩形查詢。
            const int maxMaskCells = 1024 * 1024;
            long width = (long)x1 - x0 + 1;
            long height = (long)y1 - y0 + 1;
            int stride = 0;
            bool[] protectedCells = null;
            if (rooms.Count > 0 && width > 0 && height > 0 && width <= maxMaskCells / height)
            {
                stride = (int)width;
                protectedCells = new bool[(int)(width * height)];
                foreach (var r in rooms)
                {
                    int left = Math.Max(x0, r.x0 - 1), right = Math.Min(x1, r.x1 + 1);
                    int bottom = Math.Max(y0, r.y0 - 1), top = Math.Min(y1, r.y1 + 1);
                    if (left > right) continue;
                    for (int y = bottom; y <= top; y++)
                        Array.Fill(protectedCells, true, (y - y0) * stride + left - x0, right - left + 1);
                }
            }

            bool InAnyRoomProtected(int x, int y)
            {
                if (protectedCells != null && x >= x0 && x <= x1 && y >= y0 && y <= y1)
                    return protectedCells[(y - y0) * stride + x - x0];
                foreach (var r in rooms)
                    if (x >= r.x0 - 1 && x <= r.x1 + 1 && y >= r.y0 - 1 && y <= r.y1 + 1)
                        return true;
                return false;
            }

            void MarkBlockOpen(int bx0, int by0, int bx1, int by1)
            {
                for (int x = Math.Max(bx0, x0); x <= Math.Min(bx1, x1); x++)
                    for (int y = Math.Max(by0, y0); y <= Math.Min(by1, y1); y++)
                        if (!InAnyRoomProtected(x, y)) open.Add((x, y));
            }

            // 整個 wx x wy 區塊有沒有踩到房間保護區。
            //
            // 【一定要整塊看，不能只看原點那一格】MarkBlockOpen 是**逐格**過濾的，
            // 所以只要原點沒踩到就接受這個格網格的話，挖出來的會是「被房間啃掉一角的走道」——
            // 走道被啃掉一排就少了它唯一的那條 lane，在移動判定下完全走不過去
            // (見 minPassableWidth)。
            //
            // 【為什麼一直沒被抓到】接受條件的粒度(看一格)跟實際開挖的粒度(看每一格)不一致，
            // 挖出來的窄走道在**幾何上仍然連通**，所以 FloodFillReachable / ForceConnect /
            // RegrowMazeAroundRooms / 最後補牆這四道檢查全部回報正常。
            bool BlockProtected(int bx, int by)
            {
                for (int x = bx; x < bx + wx; x++)
                    for (int y = by; y < by + wy; y++)
                        if (InAnyRoomProtected(x, y)) return true;
                return false;
            }

            var visited = new HashSet<(int cx, int cy)>();
            var frontier = new List<(int fromCx, int fromCy, int toCx, int toCy)>();
            void AddNeighbor(int cx, int cy, int tx, int ty)
            {
                if (tx < x0 || tx + wx - 1 > x1 || ty < y0 || ty + wy - 1 > y1) return;
                if (visited.Contains((tx, ty))) return;
                frontier.Add((cx, cy, tx, ty));
            }

            void AddFrontier(int cx, int cy)
            {
                // 候選加入順序會影響後續 rng.Next 對應的格子。
                AddNeighbor(cx, cy, cx + stepX, cy);
                AddNeighbor(cx, cy, cx - stepX, cy);
                AddNeighbor(cx, cy, cx, cy + stepY);
                AddNeighbor(cx, cy, cx, cy - stepY);
            }

            // 種子：目前每一個「已連通」且不在房間禁區裡的格網格子，全部一起當生長樹起點
            for (int cx = FirstLatticeAtOrBefore(x0, originX, stepX); cx <= x1; cx += stepX)
            for (int cy = FirstLatticeAtOrBefore(y0, originY, stepY); cy <= y1; cy += stepY)
            {
                if (BlockProtected(cx, cy)) continue;
                if (!reachable.Contains((cx, cy))) continue;
                visited.Add((cx, cy));
                AddFrontier(cx, cy);
            }

            Action<int, int, int, int> markBlockOpen = MarkBlockOpen;
            while (frontier.Count > 0)
            {
                int i = rng.Next(frontier.Count);
                var (fcx, fcy, tcx, tcy) = frontier[i];
                frontier.RemoveAt(i);
                if (visited.Contains((tcx, tcy))) continue;
                if (BlockProtected(tcx, tcy)) continue;     // 整塊都要避開，見 BlockProtected

                MarkConnector(fcx, fcy, tcx, tcy, wx, wy, markBlockOpen);
                MarkBlockOpen(tcx, tcy, tcx + wx - 1, tcy + wy - 1);
                visited.Add((tcx, tcy));
                AddFrontier(tcx, tcy);
            }
        }

        /// <summary>
        /// 從 start 開始對 open 集合做真正的 4 方向可達性驗證(BFS/flood fill)，回傳所有走得到的座標。
        /// 「格子還在 open 集合裡」不等於「走得到」——StampRoomsIntoMaze 為了圍出房間牆會 Remove
        /// 掉原本迷宮鑿好的走道，可能剛好把某條唯一路徑攔腰砍斷，兩側格子各自都還開著、但已經斷開。
        /// 這是唯一能抓出「表面上 open、實際上孤立」這種情況的辦法，單純查 HashSet.Contains 查不出來。
        /// </summary>
        public static HashSet<(int x, int y)> FloodFillReachable(
            HashSet<(int x, int y)> open, Vec2 start, int x0, int x1, int y0, int y1)
        {
            var reachable = new HashSet<(int x, int y)>();
            var startTile = (start.x, start.y);
            if (!open.Contains(startTile)) return reachable;

            var queue = new Queue<(int x, int y)>();
            reachable.Add(startTile);
            queue.Enqueue(startTile);

            (int dx, int dy)[] dirs = { (1, 0), (-1, 0), (0, 1), (0, -1) };
            while (queue.Count > 0)
            {
                var (cx, cy) = queue.Dequeue();
                foreach (var (dx, dy) in dirs)
                {
                    int nx = cx + dx, ny = cy + dy;
                    if (nx < x0 || nx > x1 || ny < y0 || ny > y1) continue;
                    if (!open.Contains((nx, ny)) || !reachable.Add((nx, ny))) continue;
                    queue.Enqueue((nx, ny));
                }
            }
            return reachable;
        }

        /// <summary>
        /// 安全網：走 FloodFillReachable 真正驗證過、確定 anchorB 從 anchorA 走不到時才會被呼叫
        /// (可能是 corridorWidth 造成格網沒對齊，也可能是房間鑿牆把唯一路徑砍斷)。這裡強制開通
        /// target(anchorB)附近 corridorWidth 見方的區塊，再沿著 target→toward(anchorA)的直線
        /// (先橫後直)逐格鑿開。
        /// 停止條件用呼叫端傳進來的 reachable(從 anchorA flood fill 驗證過的「真的走得到」集合)，
        /// 不能用 open.Contains——open 裡可能還留著跟 anchorA 已經斷開的孤立口袋(被房間鑿牆切斷
        /// 的殘留走道，或另一個一樣沒連上 anchorA 的房間)，如果拿 open 當停止條件，直線走到這種
        /// 孤島就會誤判「已經接上」提早收工，anchorB 其實還是連不到 anchorA。toward 一定是
        /// anchorA、必然在 reachable 裡，所以這個迴圈保證會走到底、不會有走不到的情形。
        /// </summary>
        public static void ForceConnect(HashSet<(int x, int y)> open, HashSet<(int x, int y)> reachable,
            Vec2 target, Vec2 toward, int corridorWidth)
        {
            int wx = CorridorX(corridorWidth), wy = CorridorY(corridorWidth);
            for (int dx = 0; dx < wx; dx++)
                for (int dy = 0; dy < wy; dy++)
                    open.Add((target.x + dx, target.y + dy));

            int x = target.x, y = target.y;
            while (x != toward.x)
            {
                x += x < toward.x ? 1 : -1;
                if (reachable.Contains((x, y))) return; // 真的接上 anchorA 這一側了，不用再鑿
                open.Add((x, y));
            }
            while (y != toward.y)
            {
                y += y < toward.y ? 1 : -1;
                if (reachable.Contains((x, y))) return;
                open.Add((x, y));
            }
        }
    }
}
