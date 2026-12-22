using System;

namespace BMC.Core
{
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public partial class Singleton<T> where T : Singleton<T>
    {
        private static T instance;
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // 唯讀物件沒有 Clear，整個 Editor 期間共用同一份即可
        private static readonly object lockObject = new object();

        protected Singleton()
        {
            // 受保護的建構子，防止外部實例化
        }

        public static T Instance
        {
            get
            {
                if (instance == null)
                {
                    lock (lockObject)
                    {
                        if (instance == null)
                        {
                            instance = Activator.CreateInstance<T>();
                            instance.Init();
                        }
                    }
                }
                return instance;
            }
        }

        protected virtual void Init() { }
    }
}
