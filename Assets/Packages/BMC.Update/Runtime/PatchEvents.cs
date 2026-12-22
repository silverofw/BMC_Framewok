using System;

namespace BMC.Update
{
    /// <summary>更新流程事件訊息的標記介面。</summary>
    public interface IEventMessage
    {
    }

    /// <summary>
    /// 更新流程的事件匯流排，沿用 Core 的 EventHandler。
    /// 分兩條頻道：Patch 是流程通知畫面，User 是畫面（玩家按鈕）通知流程。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    internal static partial class PatchEvents
    {
        public enum Channel
        {
            Patch,
            User,
        }

        private static BMC.Core.EventHandler bus = new BMC.Core.EventHandler();

        public static void Listen(Channel channel, Action<IEventMessage> callback)
            => bus.Register<Channel, IEventMessage>(channel, callback);

        public static void Unlisten(Channel channel, Action<IEventMessage> callback)
            => bus.UnRegister<Channel, IEventMessage>(channel, callback);

        public static void Send(Channel channel, IEventMessage message)
            => bus.Send<Channel, IEventMessage>(channel, message);
    }
}
