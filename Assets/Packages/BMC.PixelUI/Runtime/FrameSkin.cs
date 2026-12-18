using System.Collections.Generic;
using UnityEngine.UIElements;

namespace BMC.PixelUI
{
    public static class FrameSkin
    {
        public static void SelectClass(VisualElement element, string prefix,
            IEnumerable<(string id, string nameKey)> choices, string selected)
        {
            foreach (var (id, _) in choices)
                element.EnableInClassList(prefix + id, selected == id);
        }

        public static void SelectWidth(VisualElement element, string prefix, int min, int max, int selected)
        {
            for (int width = min; width <= max; width++)
                element.EnableInClassList(prefix + width, selected == width);
        }
    }
}
