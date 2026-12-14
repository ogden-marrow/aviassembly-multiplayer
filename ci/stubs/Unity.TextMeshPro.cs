// Empty declarations of the parts of TextMeshPro the mod uses.
using UnityEngine;
using UnityEngine.UI;

namespace TMPro
{
    public enum TextAlignmentOptions { Left = 513, Center = 514, Right = 516 }
    public enum TextWrappingModes { NoWrap, Normal }
    public enum TextOverflowModes { Overflow, Ellipsis }
    public static class ShaderUtilities { public static int ID_OutlineWidth, ID_OutlineColor; }
    public abstract class TMP_Asset : ScriptableObject { public Material material { get; set; } }
    public class TMP_FontAsset : TMP_Asset { }
    public abstract class TMP_Text : MaskableGraphic
    {
        public virtual string text { get; set; }
        public TMP_FontAsset font { get; set; }
        public virtual Material fontSharedMaterial { get; set; }
        public float fontSize { get; set; }
        public TextAlignmentOptions alignment { get; set; }
        public TextWrappingModes textWrappingMode { get; set; }
        public TextOverflowModes overflowMode { get; set; }
        public bool richText { get; set; }
        public new Transform transform => null;
        public RectTransform rectTransform => null;
    }
    public class TextMeshProUGUI : TMP_Text { }
}
