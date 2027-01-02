using BMC.Core;
using Cysharp.Threading.Tasks;
using Google.Protobuf;
using InfiniteMap.Proto;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq; 
using System.Threading;
using UnityEngine;

namespace InfiniteMap.Unity
{
    public delegate EntityProto FetchEntityDataDelegate(long guid);
    public delegate ChunkProto GenerateEmptyChunkDelegate(int worldId, CPos cPos);
    public delegate bool ChunkRetainCondition(ChunkProto chunkData); // 【新增】外部定義的區塊保留條件

    /// <summary>
    /// 純 C# 的世界控制器
    /// 負責與 World 框架溝通，並處理 Unity 端的 IO 序列化與實體管理
    /// </summary>
    [global::Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public partial class InfiniteWorldController
    {
        public int WorldId { get; private set; }
        public int ChunkSize { get; private set; }
        public int LoadRadius { get; private set; }
        public float TileSize { get; private set; }
        
        public bool IsEditorMode { get; private set; }

        private static readonly Dictionary<string, SemaphoreSlim> _fileLocks = new Dictionary<string, SemaphoreSlim>();
        [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        private static readonly object _fileLocksLock = new object();

        // 實體狀態快取防護：防止非同步加載不及時，導致存檔時被誤判為空而抹除資料
        private Dictionary<long, EntityProto> _entityStateCache = new Dictionary<long, EntityProto>();

        /// <summary>
        /// 讀取快取中的實體最新資料，不需要這個實體真的被上層(例如 ECS)實體化。給想在不建立
        /// 完整運行時物件的情況下，直接查詢原始 EntityProto 的呼叫端使用(例如大量、被動、
        /// 不需要主動行為的地形類 entity)。找不到回傳 null。
        /// </summary>
        public EntityProto GetCachedEntityData(long guid)
        {
            return _entityStateCache.TryGetValue(guid, out var proto) ? proto : null;
        }

        /// <summary>
        /// 主動寫入/更新快取中的實體資料。給不透過完整 ECS 實體化、卻仍需要修改某個 entity
        /// 最新狀態的呼叫端使用——例如把一個原本在快取中的實體臨時實體化、修改後又還原，
        /// 這裡讓還原後的最新狀態能被 GetCachedEntityData 查到，不用等到下一次真正整塊存檔
        /// (SaveChunkStateAsync)才會更新快取。
        /// </summary>
        public void UpdateCachedEntityData(EntityProto proto)
        {
            if (proto == null) return;
            _entityStateCache[proto.Guid] = proto.Clone();
        }

        private static SemaphoreSlim GetFileLock(string filePath)
        {
            lock (_fileLocksLock)
            {
                if (!_fileLocks.TryGetValue(filePath, out var semaphore))
                {
                    semaphore = new SemaphoreSlim(1, 1);
                    _fileLocks[filePath] = semaphore;
                }
                return semaphore;
            }
        }

        // 清掉目前未被持有(CurrentCount==1)的檔案鎖，避免無邊際地圖長時間探索後 _fileLocks 無限增長。
        // 只移除閒置鎖，且不 Dispose(本專案未使用 AvailableWaitHandle，SemaphoreSlim 無非受控資源需釋放)，
        // 即使極端競態下仍有他處持有舊參照也不會拋 ObjectDisposedException。
        private static void CleanupIdleFileLocks()
        {
            lock (_fileLocksLock)
            {
                var idleKeys = new List<string>();
                foreach (var kv in _fileLocks)
                {
                    if (kv.Value.CurrentCount == 1)
                        idleKeys.Add(kv.Key);
                }
                foreach (var k in idleKeys)
                    _fileLocks.Remove(k);
            }
        }

        public event System.Action<EntityProto, long> OnEntitySpawn;
        public FetchEntityDataDelegate OnEntitySerialize;
        public event System.Action<long> OnEntityDestroy;
        public GenerateEmptyChunkDelegate OnGenerateEmptyChunk;

        /// <summary>
        /// 寫檔前把一個實體的資料壓小（上層實作，例如拿掉跟設定表相同的值，讓改表能套到舊存檔、檔案變小；BMC.InfiniteMap 1.0.20）。
        /// 拿到的一定是要寫進檔案的複本，可以就地修改。不設就原樣寫。
        /// 地圖編輯器烘焙（IsEditorMode）不壓：烘出來的預設地圖保留完整資料，離線工具照舊讀得懂。
        /// </summary>
        public static System.Action<EntityProto> CompactEntityForSave;

        /// <summary>
        /// 讀檔解析後把一個實體的資料補回完整（<see cref="CompactEntityForSave"/> 的反向），之後在記憶體裡一律是完整資料。
        /// 可能在背景執行緒呼叫（chunk 解析不在主執行緒），實作只能讀唯讀資料、不能碰 Unity API。
        /// </summary>
        public static System.Action<EntityProto> ExpandEntityAfterLoad;

        /// <summary>
        /// 這個實體是不是「只有資料」的那種（例如地板）：沒有活的物件，資料只從載入中的區塊查得到、改得到。
        /// 回 true 的，區塊卸載時抄寫壓縮改在背景執行緒做 —— 一格常有上千筆，全在主執行緒抄會卡住畫面。
        /// 卸載中的區塊已經查不到，不會有人同時在改。不設就照舊全部在主執行緒抄。
        /// 設了的話，<see cref="CompactEntityForSave"/> 也會在背景執行緒被呼叫：只能讀唯讀資料，不能碰 Unity API。
        /// </summary>
        public static System.Func<EntityProto, bool> IsDataOnlyEntity;

        /// <summary>卸載區塊時，主執行緒一幀最多花幾毫秒；超過就等下一幀再做。</summary>
        public static float UnloadBudgetMs = 6f;

        /// <summary>要寫進檔案的那一份：有壓縮就複製一份再壓（活資料不能動）；沒壓縮時 <paramref name="mustCopy"/> 決定要不要複製。</summary>
        private EntityProto ForDisk(EntityProto e, bool mustCopy)
        {
            if (CompactEntityForSave == null || IsEditorMode)
                return mustCopy ? e.Clone() : e;
            var copy = e.Clone();
            try { CompactEntityForSave(copy); return copy; }
            catch (Exception ex)
            {
                Debug.LogError($"[InfiniteWorldController] 壓縮實體失敗，原樣寫入 Guid {e.Guid}: {ex}");
                return mustCopy ? e.Clone() : e;
            }
        }

        /// <summary>剛從檔案解析出來的 chunk：每個實體補回完整資料。</summary>
        private static void ExpandAfterLoad(ChunkProto chunk)
        {
            if (ExpandEntityAfterLoad == null || chunk == null)
                return;
            foreach (var e in chunk.Entities)
            {
                try { ExpandEntityAfterLoad(e); }
                catch (Exception ex) { Debug.LogError($"[InfiniteWorldController] 展開實體失敗 Guid {e.Guid}: {ex}"); }
            }
        }

        private World _world;

        private string _saveDirectory => IsEditorMode ? 
            Path.Combine(Application.dataPath, "yoo", "DefaultPackage", "Proto", "InfiniteMap", ZoneName(WorldId)) : 
            Path.Combine(_saveBasePath, ZoneName(WorldId));

        private string _saveBasePath;

        private static string ZoneName(int worldId) => "Zone_" + worldId.ToString();

        /// <summary>chunk 的資源名稱（不含副檔名），存檔檔名是它加上 .bytes。</summary>
        private static string ChunkName(int worldId, int cx, int cy) =>
            $"chunk_{worldId.ToString()}_{cx.ToString()}_{cy.ToString()}";

        private CPos _lastPlayerChunkPos = new CPos(int.MaxValue, int.MaxValue);
        private bool _isFirstUpdate = true;

        // 【保險機制】UpdateWorldFocus 只有在玩家實際移動時才會被呼叫。如果某次區塊載入
        // 中途被中斷(見 World.DoUpdateFocusAsync 的修正)、玩家又剛好停在原地不再移動，
        // 就永遠不會有任何東西再觸發重新嘗試載入。這裡定期用「最後一次已知的焦點位置」
        // 重新呼叫一次 UpdateWorldFocus：如果上次已經完整載入成功，World 內部的
        // lastUpdateCPos 早已跟目前位置一致，這裡只是多一次幾乎零成本的比較就返回；
        // 只有真的還有東西沒載入完成時，才會真正重新嘗試補齊。
        private Vector3 _lastFocusPosition;
        private bool _hasFocusPosition = false;
        private float _selfHealTimer = 0f;
        private const float SelfHealIntervalSeconds = 2f;

        private List<IGlobalSystem> _subSystem = new List<IGlobalSystem>();

        /// <summary>
        /// 已經被換下來了（Shutdown）。之後不再呼叫任何子系統、不再發 OnEntitySpawn／OnEntityDestroy，
        /// 焦點與載入半徑的變更一律忽略；Init（同一個 Controller 換 Zone）會重新啟用。
        /// </summary>
        public bool IsShutdown { get; private set; }

        /// <summary>子系統清單；Shutdown 之後是空的（子系統多半是全域單例，已經在服務下一張地圖）。</summary>
        // 型別用 List 而不是 IReadOnlyList：Tick 每幀都 foreach，走介面的話每次都會配置一個列舉器。
        private List<IGlobalSystem> ActiveSubsystems => IsShutdown ? _noSubSystem : _subSystem;

        private readonly List<IGlobalSystem> _noSubSystem = new List<IGlobalSystem>(0);

        /// <summary>
        /// 換場景時把這個 Controller 關掉。
        ///
        /// 【為什麼需要】子系統（AtomECSMgr 等）是全域單例、同時註冊在新舊兩個 Controller 上，
        /// 回呼只帶 CPos、不帶是哪個世界。舊的 Controller 沒走 DestroyAndSaveAllAsync 就被換掉時
        /// （例：登入畫面進存檔），它的世界還活著；新場景一推載入半徑或焦點，舊世界就在背景
        /// 一塊塊卸載，子系統照座標清掉的是**新地圖**的貼圖 —— 畫面上整塊變黑。
        ///
        /// 已經 DestroyAndSaveAllAsync 過的 Controller 呼叫這個也安全（只是把旗標立起來）。
        /// 不存檔：要存請先 await DestroyAndSaveAllAsync。
        /// </summary>
        public void Shutdown()
        {
            if (IsShutdown) return;
            IsShutdown = true;
            _hasFocusPosition = false;
            _world?.Abort();
        }

        public void Init(int worldId, int chunkSize, int loadRadius, float tileSize, string saveBasePath, bool isEditorMode = false, int loadDelayMs = 250, int chunkLoadIntervalMs = 50)
        {
            IsEditorMode = isEditorMode;
            WorldId = worldId;
            ChunkSize = chunkSize;
            LoadRadius = loadRadius;
            TileSize = tileSize;
            _saveBasePath = saveBasePath;

            IsShutdown = false;
            _entityStateCache.Clear(); // 初始化時清空快取
            CleanupIdleFileLocks();    // 每次載入地圖時回收閒置的檔案鎖，避免 static 字典無限增長

            // 換 Zone 時重置保險機制的狀態，避免沿用上一個世界的焦點位置
            _hasFocusPosition = false;
            _selfHealTimer = 0f;

            if (!Directory.Exists(_saveDirectory))
                Directory.CreateDirectory(_saveDirectory);

            _world = new World(ChunkSize, LoadRadius, loadDelayMs, chunkLoadIntervalMs)
            {
                OnLoadChunkAsync = LoadChunkFromDiskAsync,
                OnSaveChunkAsync = SaveAndUnloadChunkAsync
            };

            foreach (var s in ActiveSubsystems)
            {
                s.Init(chunkSize, saveBasePath, worldId);
            }
        }

        /// <summary>
        /// 執行期調整載入半徑(攝影機拉遠時要多載一圈，否則可視範圍會超出已載入的 chunk，
        /// 玩家看到的是地圖邊緣的空白)。
        ///
        /// 【為什麼要自己再推一次焦點】World 的早退是比對 chunk 座標，玩家站著不動時
        /// 光改半徑不會觸發任何載入。World.LoadRadius 的 setter 已經把 lastUpdateCPos 重置了，
        /// 這裡補一次 UpdateFocusAsync 讓新增的那一圈立刻開始載入。
        /// 縮小半徑時走的是同一條路：多出來的 chunk 會在那次 focus 更新裡被存檔卸載。
        /// </summary>
        public void SetLoadRadius(int loadRadius)
        {
            if (IsShutdown) return;
            loadRadius = Mathf.Max(1, loadRadius);
            if (LoadRadius == loadRadius) return;
            LoadRadius = loadRadius;

            if (_world == null) return;
            _world.LoadRadius = loadRadius;
            if (_hasFocusPosition)
                _world.UpdateFocusAsync(ToPos3(_lastFocusPosition)).Forget();
        }

        public void RegisterGlobalSystem(IGlobalSystem sys)
        {
            _subSystem.Add(sys);
        }
        public void Tick(int scale)
        {
            foreach (var s in ActiveSubsystems)
            {
                s.Tick(1);
            }

            if (_hasFocusPosition && _world != null)
            {
                _selfHealTimer += UnityEngine.Time.deltaTime * Mathf.Max(scale, 1);
                if (_selfHealTimer >= SelfHealIntervalSeconds)
                {
                    _selfHealTimer = 0f;
                    // 直接呼叫 World，不透過 UpdateWorldFocus：UpdateWorldFocus 會先比對
                    // chunk 座標，位置沒變就整個跳過，但這裡就是要在「位置沒變」的情況下
                    // 也讓 World 有機會重新檢查、補齊漏掉的 chunk。
                    _world.UpdateFocusAsync(ToPos3(_lastFocusPosition)).Forget();
                }
            }
        }

        private Pos3 ToPos3(Vector3 worldPosition)
        {
            return new Pos3(
                Mathf.FloorToInt(worldPosition.x / TileSize),
                Mathf.FloorToInt(worldPosition.y / TileSize),
                Mathf.FloorToInt(worldPosition.z / TileSize)
            );
        }

        public void UpdateWorldFocus(Vector3 playerPosition)
        {
            if (_world == null || IsShutdown) return;

            _lastFocusPosition = playerPosition;
            _hasFocusPosition = true;
            _selfHealTimer = 0f;

            Pos3 playerPos = ToPos3(playerPosition);

            CPos currentChunkPos = playerPos.ToCPos(ChunkSize);

            if (_isFirstUpdate || currentChunkPos.x != _lastPlayerChunkPos.x || currentChunkPos.y != _lastPlayerChunkPos.y)
            {
                _isFirstUpdate = false;
                _lastPlayerChunkPos = currentChunkPos;
                _world.UpdateFocusAsync(playerPos).Forget();
            }
        }

        public void AddRuntimeEntity(long guid, int config, Pos3 pos)
        {
            if (guid == 0 || _world == null) return;

            foreach (var s in ActiveSubsystems)
            {
                if(s.OnRuntimeEntityAdd(guid, config, pos))
                    return;
            }

            CPos cPos = pos.ToCPos(ChunkSize);

            var activeChunks = GetActiveChunks();
            if (activeChunks != null && activeChunks.TryGetValue(cPos, out Chunk chunk))
            {
                chunk.AddEntity(guid, pos);
            }
        }

        public void RemoveRuntimeEntity(long guid, Pos3 pos)
        {
            if (guid == 0 || _world == null) return;

            foreach (var s in ActiveSubsystems)
            {
                if(s.OnRuntimeEntityRemove(guid, pos))
                    return;
            }

            CPos cPos = pos.ToCPos(ChunkSize);

            var activeChunks = GetActiveChunks();
            if (activeChunks != null && activeChunks.TryGetValue(cPos, out Chunk chunk))
            {
                chunk.RemoveEntity(guid, pos);
                _entityStateCache.Remove(guid); // 真實移除時，連同快取一起清除
            }
        }

        public void MoveRuntimeEntity(long guid, Pos3 oldPos, Pos3 newPos)
        {
            if (guid == 0 || _world == null || oldPos == newPos) return;

            foreach (var s in ActiveSubsystems)
            {
                if(s.OnRuntimeEntityMove(guid, oldPos, newPos))
                    return;
            }

            CPos oldCPos = oldPos.ToCPos(ChunkSize);
            CPos newCPos = newPos.ToCPos(ChunkSize);

            var activeChunks = GetActiveChunks();
            if (activeChunks == null) return;

            // 【修正】目標 chunk 若還沒串流載入完成(區塊載入是分批延遲的，理論上邊界情況下
            // 可能發生)，先前的寫法會照樣把實體從舊 chunk 移除，但因為 TryGetValue 找不到新
            // chunk 就直接放棄「加回去」——實體從此兩邊都追蹤不到，之後存檔(DestroyAndSaveAllAsync
            // 只存 activeChunks 裡看得到的實體)就會憑空漏掉它。改成：加不進新 chunk 就整個不搬，
            // 讓實體維持在舊 chunk 的紀錄裡，等下一次真正移動、目標 chunk 已經載入完成時再搬過去，
            // 寧可暫時位置紀錄稍舊，也不要讓實體變成完全追蹤不到。
            if (!activeChunks.TryGetValue(newCPos, out Chunk newChunk))
            {
                Debug.LogWarning($"[World] MoveRuntimeEntity: 目標 chunk {newCPos} 尚未載入，guid {guid} 暫緩搬移(仍留在 {oldCPos})。");
                return;
            }

            if (activeChunks.TryGetValue(oldCPos, out Chunk oldChunk) && oldChunk.Entities.Contains(guid))
            {
                oldChunk.RemoveEntity(guid, oldPos);
            }
            else
            {
                // 【舊座標算出來的 chunk 裡沒有它】上面「暫緩搬移」之後，實體還掛在當初那個 chunk，
                // 座標卻已經是新的了；下一次移動照座標算舊 chunk 會算錯格，原本那格就一直掛著它，
                // 存檔時兩格都寫一份 —— 讀回來同一個 guid 生兩次。所以算錯就到所有載入中的 chunk 找出來移掉。
                foreach (var c in activeChunks.Values)
                {
                    if (c != newChunk && c.Entities.Contains(guid))
                        c.RemoveEntity(guid, oldPos);
                }
            }

            if (!newChunk.Entities.Contains(guid))
                newChunk.AddEntity(guid, newPos);
            else
            {
                newChunk.RemoveEntity(guid, oldPos);
                newChunk.AddEntity(guid, newPos);
            }
        }
        
        public async UniTask DestroyAndSaveAllAsync()
        {
            if (_world != null)
            {
                Log.Verbose($"[InfiniteWorldController] 準備強制儲存並卸載 Zone_{WorldId} 所有的活躍區塊...");
                await _world.DestroyAndSaveAllAsync();
                Log.Verbose($"[InfiniteWorldController] Zone_{WorldId} 已安全完成所有存檔與資源釋放。");
            }
            // 先讓場景物件資料寫回個別sys
            foreach (var s in ActiveSubsystems)
            {
                await s.SaveAsync();
            }
        }

        public async UniTask<bool> TransferEntityToZoneAsync(long guid, int targetWorldId, Pos3 targetPos)
        {
            if (guid == 0) return false;
            if (OnEntitySerialize == null) return false;

            EntityProto liveProto = OnEntitySerialize.Invoke(guid);
            // 如果拿不到畫面上的狀態，嘗試從快取拿取
            if (liveProto == null && !_entityStateCache.TryGetValue(guid, out liveProto)) return false;

            EntityProto entityProto = liveProto.Clone();

            Pos3 oldPos = new Pos3(entityProto.Pos.X, entityProto.Pos.Y, entityProto.Pos.H);
            RemoveRuntimeEntity(guid, oldPos);

            entityProto.Pos.X = targetPos.x;
            entityProto.Pos.Y = targetPos.y;
            entityProto.Pos.H = targetPos.h;

            int cx = Mathf.FloorToInt((float)targetPos.x / ChunkSize);
            int cy = Mathf.FloorToInt((float)targetPos.y / ChunkSize);

            // 與 _saveDirectory / WipeZoneDataAsync 保持一致：編輯器模式寫入 Assets 內的預設 proto 路徑，
            // 否則載入(讀 Assets)與轉移寫入(寫 persistentData)會落在不同位置導致轉移不生效。
            string targetDirectory = IsEditorMode ?
                Path.Combine(Application.dataPath, "yoo", "DefaultPackage", "Proto", "InfiniteMap", ZoneName(targetWorldId)) :
                Path.Combine(_saveBasePath, ZoneName(targetWorldId));
            if (!Directory.Exists(targetDirectory)) Directory.CreateDirectory(targetDirectory);

            string fileName = ChunkName(targetWorldId, cx, cy) + ".bytes";
            string filePath = Path.Combine(targetDirectory, fileName);

            ChunkProto chunkProto = null;
            var fileLock = GetFileLock(filePath);
            await fileLock.WaitAsync();

            try
            {
                string location = ChunkName(targetWorldId, cx, cy);
                if (File.Exists(filePath))
                {
                    try { chunkProto = ChunkProto.Parser.ParseFrom(await ChunkFile.ReadAsync(filePath)); }
                    catch (InvalidDataException e)
                    {
                        Debug.LogError($"[Transfer] 目標壓縮存檔損毀，中止寫入避免覆蓋 {filePath}: {e}");
                        return false;
                    }
                    catch (Exception e) { Debug.LogError($"[Transfer] 讀取目標存檔失敗: {e}"); }
                }
                else
                {
                    byte[] defaultData = null;
                    try
                    {
                        if (ResMgr.Instance.Check(location))
                        {
                            var asset = await ResMgr.Instance.LoadAssetAsync<TextAsset>(location);
                            if (asset != null) defaultData = asset.bytes;
                        }
                    }
                    catch (Exception e) { Debug.LogWarning($"[Transfer] 讀取預設地圖失敗: {e}"); }
                    
                    if (defaultData != null && defaultData.Length > 0)
                    {
                        try { chunkProto = ChunkProto.Parser.ParseFrom(defaultData); } 
                        catch (Exception e) { Debug.LogError($"[Transfer] 解析預設地圖失敗: {e}"); }
                    }
                }

                if (chunkProto == null)
                {
                    if (OnGenerateEmptyChunk != null) 
                    {
                        try { chunkProto = OnGenerateEmptyChunk.Invoke(targetWorldId, new CPos(cx, cy)); }
                        catch (Exception e) { Debug.LogError($"[Transfer] 創建新區塊失敗: {e}"); }
                    }
                    if (chunkProto == null) chunkProto = new ChunkProto { Cx = cx, Cy = cy, LastTime = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds() };
                }

                for (int i = chunkProto.Entities.Count - 1; i >= 0; i--)
                {
                    if (chunkProto.Entities[i].Guid == guid) chunkProto.Entities.RemoveAt(i);
                }

                // 目標檔裡其他實體維持檔案上的樣子（已壓縮的照舊），只把這一個壓好放進去
                chunkProto.Entities.Add(ForDisk(entityProto, mustCopy: false));
                byte[] dataToSave = chunkProto.ToByteArray();
                if (!IsEditorMode) dataToSave = ChunkFile.Pack(dataToSave);
                ChunkFile.Write(filePath, dataToSave);
                return true;
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[InfiniteWorldController] 跨 Zone 寫入失敗: {ex.Message}");
                return false;
            }
            finally
            {
                fileLock.Release();
            }
        }

        public async UniTask ForceSaveAllAsync()
        {
            foreach (var s in ActiveSubsystems)
            {
                await s.SaveAsync();
            }
            if (_world == null) return;
            var activeChunks = GetActiveChunks();
            if (activeChunks == null || activeChunks.Count == 0) return;

            List<UniTask> saveTasks = new List<UniTask>();
            List<CPos> keysToSave = new List<CPos>(activeChunks.Keys);

            foreach (var cPos in keysToSave)
            {
                Chunk chunk = activeChunks[cPos];
                saveTasks.Add(SaveChunkStateAsync(chunk));
            }

            await UniTask.WhenAll(saveTasks);
        }

        public async UniTask SwitchZoneAsync(int newWorldId)
        {
            await DestroyAndSaveAllAsync();

            Init(newWorldId, ChunkSize, LoadRadius, TileSize, _saveBasePath, IsEditorMode);
            _isFirstUpdate = true;
            Log.Verbose($"[World] ===== 已成功切換至 Zone_{newWorldId} =====");
        }

        // 【新增】清理指定 WorldId 的存檔，並提供委派讓外部決定哪些區塊要保留
        public async UniTask WipeZoneDataAsync(int targetWorldId, ChunkRetainCondition retainCondition = null)
        {
            string targetDirectory = IsEditorMode ? 
                Path.Combine(Application.dataPath, "yoo", "DefaultPackage", "Proto", "InfiniteMap", ZoneName(targetWorldId)) : 
                Path.Combine(_saveBasePath, ZoneName(targetWorldId));

            if (!Directory.Exists(targetDirectory)) return;

            string[] files = Directory.GetFiles(targetDirectory, "chunk_*.bytes");
            foreach (string filePath in files)
            {
                bool shouldRetain = false;

                // 如果有提供保留判定，則先讀取該區塊資料進行判斷
                if (retainCondition != null)
                {
                    var fileLock = GetFileLock(filePath);
                    await fileLock.WaitAsync();
                    try
                    {
                        if (File.Exists(filePath))
                        {
                            byte[] data = await ChunkFile.ReadAsync(filePath);
                            ChunkProto chunkProto = ChunkProto.Parser.ParseFrom(data);
                            ExpandAfterLoad(chunkProto);
                            shouldRetain = retainCondition.Invoke(chunkProto);
                        }
                    }
                    catch (InvalidDataException e)
                    {
                        shouldRetain = true;
                        Debug.LogError($"[WipeZone] 壓縮存檔損毀，保留原檔避免誤刪 {filePath}: {e}");
                    }
                    catch (Exception e)
                    {
                        Debug.LogError($"[WipeZone] 讀取區塊以判定保留時發生錯誤 {filePath}: {e}");
                    }
                    finally
                    {
                        fileLock.Release();
                    }
                }

                // 如果判斷不保留，則刪除檔案
                if (!shouldRetain)
                {
                    var fileLock = GetFileLock(filePath);
                    await fileLock.WaitAsync();
                    try
                    {
                        if (File.Exists(filePath))
                        {
                            File.Delete(filePath);
                        }
                    }
                    catch (Exception e)
                    {
                        Debug.LogError($"[WipeZone] 刪除區塊存檔失敗 {filePath}: {e}");
                    }
                    finally
                    {
                        fileLock.Release();
                    }
                }
                else
                {
                    Log.Verbose($"[WipeZone] 區塊滿足保留條件 (如神蹟)，已跳過刪除: {Path.GetFileName(filePath)}");
                }
            }
        }

        // =========================================================
        // 內部 I/O 實作 (Protobuf 存取) - 加入嚴格除錯與快取機制
        // =========================================================

        private async UniTask<Chunk> LoadChunkFromDiskAsync(CPos cPos)
        {
            // 量測標記只包同一幀內做完的段落：跨過 await 才結束，錄 Profiler 時會跳「Non-matching EndSample」（1.1.8）
            using (InfiniteMapProfiler.ChunkLoad.Auto())
                foreach (var s in ActiveSubsystems)
                    s.OnChunkLoaded(cPos);

            string location = ChunkName(WorldId, cPos.x, cPos.y);
            string preferredFileName = location + ".bytes";
            string localFilePath = Path.Combine(_saveDirectory, preferredFileName);
            byte[] data = null;

            if (File.Exists(localFilePath))
            {
                var fileLock = GetFileLock(localFilePath);
                await fileLock.WaitAsync();
                try { data = await File.ReadAllBytesAsync(localFilePath); }
                catch (Exception e) { Debug.LogError($"[IO] 讀取存檔失敗 {cPos}: {e}"); }
                finally { fileLock.Release(); }
            }
            else
            {
                try
                {
                    if (ResMgr.Instance.Check(location))
                    {
                        var asset = await ResMgr.Instance.LoadAssetAsync<TextAsset>(location);
                        if (asset != null) data = asset.bytes;
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[IO] 嘗試讀取預設地圖 {location} 時發生錯誤: {e}");
                }
            }

            ChunkProto proto = null;
            if (data != null && data.Length > 0)
            {
                // 【效能，修正】ParseFrom 與 Unpack 是純 CPU 運算、不碰 Unity API，本來就該離開主執行緒，
                // 但光把這行程式碼「寫在」SwitchToMainThread() 之前不會讓它真的離開主執行緒——
                // 這個方法從呼叫端進來就一直在主執行緒跑，中間沒有任何明確的切換點，前面的
                // await File.ReadAllBytesAsync()/ResMgr 呼叫的延續預設也會被 Unity 的
                // UnitySynchronizationContext 送回主執行緒繼續執行。實測一個存了 800+ entity
                // 的 chunk，ParseFrom 反序列化要價 40ms+，整段卡在主執行緒上。這裡明確呼叫
                // SwitchToThreadPool()，才會真的讓 Unpack 與 ParseFrom 離開主執行緒，跟存檔側
                // SaveChunkStateAsync 呼叫 ToByteArray()/Pack() 前的 SwitchToThreadPool() 對稱。
                await UniTask.SwitchToThreadPool();
                try
                {
                    data = ChunkFile.Unpack(data);
                    proto = ChunkProto.Parser.ParseFrom(data);
                    ExpandAfterLoad(proto);
                }
                catch (InvalidDataException e)
                {
                    Debug.LogError($"[IO] 壓縮存檔損毀 {cPos}: {e}");
                    throw;
                }
                catch (Exception e) { Debug.LogError($"[IO] Protobuf 解析失敗，資料可能損毀 {cPos}: {e}"); }
            }

            // 【關鍵防護】確保切換回主執行緒 (Main Thread)：下面的 OnGenerateEmptyChunk
            // (程序化地圖產生器會用到 UnityEngine.Random/Mathf.PerlinNoise)跟 OnEntitySpawn
            // (建立 Unity/ECS 實體)都必須在主執行緒執行，否則觸發 Unity 實例化或 API 會失敗
            // 或被吞掉。
            await UniTask.SwitchToMainThread();
            return BuildLoadedChunk(cPos, proto);
        }

        /// <summary>讀到的內容變成活的區塊（沒有存檔就現場產生）。全程主執行緒、同一幀做完。</summary>
        private Chunk BuildLoadedChunk(CPos cPos, ChunkProto proto)
        {
            using var _loadScope = InfiniteMapProfiler.ChunkLoad.Auto();

            if (proto == null && OnGenerateEmptyChunk != null)
            {
                using (InfiniteMapProfiler.ChunkGenerate.Auto())
                {
                    try { proto = OnGenerateEmptyChunk.Invoke(WorldId, cPos); }
                    catch (Exception e) { Debug.LogError($"[Generator] 呼叫 OnGenerateEmptyChunk 發生錯誤 {cPos}: {e}"); }
                }
            }

            if (proto != null)
            {
                Chunk loadedChunk = new Chunk(cPos);
                loadedChunk.LastTime = proto.LastTime > 0 ? proto.LastTime : System.DateTimeOffset.UtcNow.ToUnixTimeSeconds();

                if (OnEntitySpawn == null)
                {
                    Debug.LogWarning($"[InfiniteWorldController] 區塊 {cPos} 正在加載，但尚未有系統註冊 OnEntitySpawn 事件！這可能導致畫面無物件產生。");
                }

                foreach (var ent in proto.Entities)
                {
                    try
                    {
                        Pos3 pos = new Pos3(ent.Pos.X, ent.Pos.Y, ent.Pos.H);
                        loadedChunk.AddEntity(ent.Guid, pos);
                        
                        // 【寫入防護快取】確保存檔時若物件來不及生成，還能用這個最後狀態寫回去。
                        // 【效能】不 Clone：ent 接下來會透過 OnEntitySpawn 直接交給上層(例如包進
                        // MapEntity/StatusComponent.proto)當作活資料的儲存體本身，讓 cache 從一開始
                        // 就跟活著的資料共用同一個物件，之後任何變動都會直接反映在這裡，不需要另外同步。
                        _entityStateCache[ent.Guid] = ent;

                        if (!IsShutdown)
                            OnEntitySpawn?.Invoke(ent, loadedChunk.LastTime);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogError($"[Spawner] 實體生成失敗！區塊: {cPos}, Guid: {ent.Guid}. 錯誤訊息: {ex}");
                    }
                }
                return loadedChunk;
            }

            return null; 
        }

        /// <param name="handOverStrays">
        /// 卸載這一格時才開：裡面掛著「座標其實在別格」的實體，而那一格正載入著，就把它交過去、不寫進這一格。
        /// 見 <see cref="HandOverStray"/>。整批存檔（ForceSaveAllAsync）不開 —— 交給已經存完的那一格會兩邊都沒寫到。
        /// </param>
        private async UniTask SaveChunkStateAsync(Chunk chunk, bool handOverStrays = false)
        {
            // 確保回到主執行緒進行序列化
            await UniTask.SwitchToMainThread();

            // 只有卸載這條路能把「只有資料」的留到背景抄：載入中的區塊隨時會被就地改（例如地板原地換一種）
            List<int> later = handOverStrays ? new List<int>() : null;
            ChunkProto proto;
            using (InfiniteMapProfiler.ChunkUnloadBuild.Auto())
                proto = BuildChunkProto(chunk, handOverStrays, later);
            // 抄好內容當下的序號：排隊時被更新的一份搶先寫完，這一份就不寫了
            long ticket = ChunkFile.NextTicket();

            // 【重要】fileName/filePath 要在切執行緒「之前」先算好：_saveDirectory 在
            // IsEditorMode(地圖編輯器烘焙工作流程)時會即時呼叫 Application.dataPath，這是
            // Unity 規定只能在主執行緒呼叫的 API，不能等到切到 thread pool 之後才算。
            string fileName = ChunkName(WorldId, chunk.Pos.x, chunk.Pos.y) + ".bytes";
            string filePath = Path.Combine(_saveDirectory, fileName);

            // 【效能】proto 到這裡已經是不再被其他執行緒碰到的純資料物件，ToByteArray()
            // 是純 CPU 運算(chunk 動輒 500~800 個 entity，這一步過去在主執行緒上實測要價
            // 70ms+，是玩家跨 chunk 邊界卡頓的主因)，離開主執行緒不影響正確性。
            await UniTask.SwitchToThreadPool();

            if (later != null)
                foreach (int i in later)
                    proto.Entities[i] = ForDisk(proto.Entities[i], mustCopy: false);

            byte[] dataToSave = proto.ToByteArray();
            if (!IsEditorMode)
                dataToSave = ChunkFile.Pack(dataToSave);

            var fileLock = GetFileLock(filePath);
            await fileLock.WaitAsync();
            try { ChunkFile.Write(filePath, dataToSave, ticket); }
            catch (Exception e) { Debug.LogError($"[IO] 寫入存檔失敗 {chunk.Pos}: {e}"); }
            finally { fileLock.Release(); }

            // 確保呼叫端(SaveAndUnloadChunkAsync/ForceSaveAllAsync 等)拿回控制權時仍在
            // 主執行緒，維持這個方法一直以來「回傳時已在主執行緒」的隱含契約。
            await UniTask.SwitchToMainThread();
        }

        /// <summary>
        /// 離開程式時的存檔：全程同步、只在主執行緒，寫完才回來。(BMC.InfiniteMap 1.0.18)
        ///
        /// 【為什麼不能用 ForceSaveAllAsync().Wait()】OnApplicationQuit 不能 await，以前是在主執行緒上 Wait(1000)
        /// 等非同步存檔；但那條路會先 await 子系統的 SaveAsync（遊戲端 AtomECS 的是 UniTask.Yield，要下一幀；
        /// 火車的 WriteAllBytesAsync 接續也排回主執行緒）——主執行緒被 Wait 卡住，下一幀永遠不來，
        /// 1 秒逾時、chunk 一格都沒寫。直接關視窗、編輯器停止 Play 時，上次換區／卸載之後的地圖變動全丟。
        ///
        /// 子系統的 SaveAsync 只觸發不等（全域檔照樣開始寫；需要下一幀的那部分本來就做不到）；
        /// chunk 照非同步存檔同一份內容（BuildChunkProto）同步寫檔，跟正在進行的卸載存檔搶同一個檔時用同一把鎖。
        /// </summary>
        public void SaveAllBlocking(int lockTimeoutMs = 2000)
        {
            foreach (var s in ActiveSubsystems)
            {
                try { s.SaveAsync().Forget(); }
                catch (Exception e) { Debug.LogError($"[Quit] 子系統存檔失敗 {s}: {e}"); }
            }
            if (_world == null) return;
            var activeChunks = GetActiveChunks();
            // 卸載到一半、檔案還沒寫完的也要存：它們已經不在載入清單裡，背景那一份不一定來得及寫
            var chunks = new List<Chunk>(_unloading);
            if (activeChunks != null) chunks.AddRange(activeChunks.Values);
            if (chunks.Count == 0) return;

            int saved = 0;
            foreach (var chunk in chunks)
            {
                string filePath = Path.Combine(_saveDirectory, ChunkName(WorldId, chunk.Pos.x, chunk.Pos.y) + ".bytes");
                var fileLock = GetFileLock(filePath);
                bool locked = false;
                try
                {
                    byte[] dataToSave = BuildChunkProto(chunk, handOverStrays: false).ToByteArray();
                    if (!IsEditorMode)
                        dataToSave = ChunkFile.Pack(dataToSave);
                    long ticket = ChunkFile.NextTicket();
                    locked = fileLock.Wait(lockTimeoutMs);
                    if (!locked)
                        Debug.LogWarning($"[Quit] {chunk.Pos} 的存檔鎖 {lockTimeoutMs}ms 內拿不到，照寫");
                    ChunkFile.Write(filePath, dataToSave, ticket);
                    saved++;
                }
                catch (Exception e) { Debug.LogError($"[Quit] 寫入存檔失敗 {chunk.Pos}: {e}"); }
                finally { if (locked) fileLock.Release(); }
            }
            Debug.Log($"[Quit] 離開程式存檔：{saved}/{chunks.Count} 格");
        }

        /// <summary>
        /// 一格 chunk 要寫進檔案的內容（主執行緒上呼叫）：問上層每個實體的最新狀態，問不到用安全快取。
        /// 非同步存檔與離開程式的同步存檔共用（SaveChunkStateAsync／SaveAllBlocking）。
        /// </summary>
        /// <param name="later">給了的話，「只有資料」的實體先原樣放進去、把位置記在這裡，由呼叫端到背景執行緒再抄寫壓縮。順序不變。</param>
        private ChunkProto BuildChunkProto(Chunk chunk, bool handOverStrays, List<int> later = null)
        {
            ChunkProto proto = new ChunkProto
            {
                Cx = chunk.Pos.x,
                Cy = chunk.Pos.y,
                LastTime = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            };

            // 走訪途中會改到 chunk.Entities，所以先抄一份；清單從池子借，不必每次配置
            using var _guidScope = UnityEngine.Pool.ListPool<long>.Get(out var guids);
            guids.AddRange(chunk.Entities);
            foreach (long guid in guids)
            {
                if (OnEntitySerialize != null)
                {
                    try
                    {
                        EntityProto latestState = OnEntitySerialize.Invoke(guid);
                        if (latestState != null && handOverStrays && HandOverStray(chunk, guid, latestState))
                            continue;
                        if (latestState != null)
                        {
                            // 【重要，不能省】這個 Clone 不是多餘的：latestState 現在通常就是上層
                            // 活資料本身的參照(例如 StatusComponent.proto)，接下來要離開主執行緒
                            // 做 ToByteArray()，這段期間主執行緒可能仍在繼續修改同一個物件(例如子彈
                            // 打中一個還沒真正卸載的實體)，沒有這個 Clone 會有跨執行緒資料競爭。
                            // （有壓縮時 ForDisk 複製後再壓，一樣不碰活資料）
                            proto.Entities.Add(ForDisk(latestState, mustCopy: true));
                            // 不 Clone：latestState 就是活資料本身，跟 cache 已經是同一個物件，這行只是
                            // 確保「這個 guid 第一次出現在 cache 裡」時把關聯建立起來，之後都是同一份。
                            _entityStateCache[guid] = latestState;
                        }
                        else if (_entityStateCache.TryGetValue(guid, out var cachedState))
                        {
                            // 【關鍵修復】OnEntitySerialize 回傳 null 有兩種情況：(1) 視覺物件還沒載入完畢
                            // 就被卸載的偶發情況，(2) 上層刻意讓某類 entity 永遠不實體化(例如大量、被動的
                            // 地形類 entity，見 GetCachedEntityData/UpdateCachedEntityData 的說明)，這種
                            // 情況下每次存檔都會合法地走到這裡。不管哪種情況都使用「安全快取資料」寫回
                            // 硬碟，避免物件在存檔中被永久抹除；但因為情況 (2) 屬於常態、數量龐大，這裡
                            // 不再逐筆記 log，避免每次存檔都洗版。
                            // 【效能】不 Clone：_entityStateCache 所有寫入點都是整筆替換(dict[guid] = x.Clone())，
                            // 從不就地修改已存在的物件，所以這裡拿到的參照可以直接放進 proto.Entities，
                            // 不需要再複製一份——地板類 entity 數量龐大(一個 chunk 500~800 個)，每次存檔
                            // 省下等量的 Clone()/GC alloc。
                            // 有壓縮時 ForDisk 會另外複製一份再壓（快取本身維持完整資料）
                            if (later != null && IsDataOnlyEntity != null && IsDataOnlyEntity(cachedState))
                            {
                                later.Add(proto.Entities.Count);
                                proto.Entities.Add(cachedState);
                            }
                            else
                                proto.Entities.Add(ForDisk(cachedState, mustCopy: false));
                        }
                    }
                    catch (Exception e)
                    {
                        Debug.LogError($"[Serialize] 序列化實體失敗 Guid {guid}: {e}");
                    }
                }
            }

            return proto;
        }

        /// <summary>
        /// 卸載中的 chunk 裡有個實體，座標其實落在另一個**載入中**的 chunk：把它的歸屬交過去，回 true（這一格不寫它）。
        ///
        /// 【為什麼要交】MoveRuntimeEntity 遇到目標 chunk 未載入會暫緩搬移，實體留在舊 chunk、座標卻是新的
        /// （傳送最常見）。舊 chunk 之後被卸載的話：存檔把實體寫進舊格的檔案，接著 OnEntityDestroy 把活著的實體
        /// 銷毀 —— 主角就這樣在自己腳下消失；之後它走進新格又被加進新格，兩個檔案各存一份，下次讀檔同一個 guid 生兩次。
        /// 交過去之後它不在這一格的 Entities 裡，卸載的銷毀迴圈也就不會碰它。
        /// 目標格沒載入就不交，照舊寫在這一格 —— 寧可位置舊，也不要哪裡都沒寫到。
        /// </summary>
        private bool HandOverStray(Chunk chunk, long guid, EntityProto state)
        {
            if (state.Pos == null)
                return false;
            var pos = new Pos3(state.Pos.X, state.Pos.Y, state.Pos.H);
            CPos home = pos.ToCPos(ChunkSize);
            if (home.Equals(chunk.Pos))
                return false;
            var activeChunks = GetActiveChunks();
            if (activeChunks == null || !activeChunks.TryGetValue(home, out Chunk owner) || owner == chunk)
                return false;

            chunk.RemoveEntity(guid, pos);
            if (!owner.Entities.Contains(guid))
                owner.AddEntity(guid, pos);
            Debug.LogWarning($"[World] 卸載 chunk {chunk.Pos} 時發現 guid {guid} 的座標在 {home}，改交給那一格。");
            return true;
        }

        /// <summary>卸載中、檔案還沒寫完的區塊。</summary>
        private readonly HashSet<Chunk> _unloading = new HashSet<Chunk>();
        private readonly System.Diagnostics.Stopwatch _unloadWatch = new System.Diagnostics.Stopwatch();
        private int _unloadFrame = -1;

        /// <summary>這一幀做卸載已經超過 <see cref="UnloadBudgetMs"/> 了嗎。連著卸好幾格時合起來算。</summary>
        private bool IsUnloadOverBudget()
        {
            if (Time.frameCount == _unloadFrame)
                return _unloadWatch.Elapsed.TotalMilliseconds >= UnloadBudgetMs;
            _unloadFrame = Time.frameCount;
            _unloadWatch.Restart();
            return false;
        }

        /// <summary>
        /// 存檔並卸載一格。清圖、抄內容、銷毀實體三段分開算時間，超過一幀的量就等下一幀（1.1.7）。
        /// 抄內容那一段一定在同一幀做完：拆開的話，東西在兩個實體之間移動會存成兩份或都沒存到。
        /// 銷毀排在寫檔之後，寫完之前實體都還在，中途關掉遊戲由 <see cref="SaveAllBlocking"/> 補存。
        /// </summary>
        private async UniTask SaveAndUnloadChunkAsync(Chunk chunk)
        {
            _unloading.Add(chunk);
            try
            {
                if (IsUnloadOverBudget()) await UniTask.Yield();
                using (InfiniteMapProfiler.ChunkUnload.Auto())
                using (InfiniteMapProfiler.ChunkUnloadClear.Auto())
                {
                    foreach (var s in ActiveSubsystems)
                    {
                        s.OnChunkUnloaded(chunk.Pos);
                    }
                }
                if (IsUnloadOverBudget()) await UniTask.Yield();
                await SaveChunkStateAsync(chunk, handOverStrays: true);
            }
            finally
            {
                _unloading.Remove(chunk);
            }

            // 確保回到主執行緒進行銷毀
            await UniTask.SwitchToMainThread();

            // 走訪途中會改到 chunk.Entities，所以先抄一份；清單從池子借，不必每次配置
            using var _guidScope = UnityEngine.Pool.ListPool<long>.Get(out var guids);
            guids.AddRange(chunk.Entities);
            int next = 0;
            while (next < guids.Count)
            {
                if (IsUnloadOverBudget()) await UniTask.Yield();
                IsUnloadOverBudget();   // 換了一幀，重新計時
                using (InfiniteMapProfiler.ChunkUnload.Auto())
                using (InfiniteMapProfiler.ChunkUnloadDestroy.Auto())
                {
                    // 每一輪至少銷毀一個，不會卡著不前進
                    do DestroyUnloaded(guids[next++]);
                    while (next < guids.Count && !IsUnloadOverBudget());
                }
            }
        }

        private void DestroyUnloaded(long guid)
        {
            // 寫檔與分批的這幾幀裡走進別格的：那一格已經收下它，不能從那裡消失
            var activeChunks = GetActiveChunks();
            if (activeChunks != null)
                foreach (var c in activeChunks.Values)
                    if (c.Entities.Contains(guid))
                        return;
            try
            {
                if (!IsShutdown)
                    OnEntityDestroy?.Invoke(guid);
            }
            catch (Exception e)
            {
                Debug.LogError($"[Destroy] 銷毀實體時發生錯誤 Guid {guid}: {e}");
            }
        }

        public Dictionary<CPos, Chunk> GetActiveChunks()
        {
            return _world?.ActiveChunks;
        }
    }
}