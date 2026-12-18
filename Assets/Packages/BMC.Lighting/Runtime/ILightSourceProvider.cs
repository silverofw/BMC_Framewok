using UnityEngine;

namespace BMC.Lighting
{
    public interface ILightSourceProvider<T>
    {
        bool TryGetLight(T source, bool outdoors, out Color target, out Color light);
        bool IsLit(T source);
        bool Flickers(T source);
        string GlowMaskName(T source, Sprite sprite);
    }
}
