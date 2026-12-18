using UnityEngine;
using UnityEngine.UIElements;

namespace BMC.PixelUI
{
    public static class TutorialImage
    {
        public static Image Create(string className)
        {
            var image = new Image { pickingMode = PickingMode.Ignore, scaleMode = ScaleMode.StretchToFill };
            image.AddToClassList(className);
            return image;
        }

        public static void Apply(Image image, Sprite sprite, int scale)
        {
            image.sprite = sprite;
            image.style.width = sprite.rect.width * scale;
            image.style.height = sprite.rect.height * scale;
        }
    }
}
