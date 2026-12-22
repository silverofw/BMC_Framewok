using System;

namespace BMC.Core
{
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public partial class Singleton<T> where T : Singleton<T>
    {
        private static T instance;

        protected Singleton()
        {
            // 受保護的建構子，防止外部實例化
        }

        public static T Instance
        {
            get
            {
                // 管理器只在主執行緒使用，不需要執行緒鎖
                if (instance == null)
                {
                    instance = Activator.CreateInstance<T>();
                    instance.Init();
                }
                return instance;
            }
        }

        protected virtual void Init() { }
    }
}
