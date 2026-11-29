using UnityEngine;
using UnityEngine.UI;

namespace BMC.SpriteStack
{
    /// <summary>
    /// 通用 Sprite Stacking UI 轉盤預覽元件。
    /// 掛載於 <see cref="Image"/> 後指定橫向 <c>slices.png</c> 與切片數，即可即時渲染與旋轉任意 3D 體素模型。
    /// </summary>
    [RequireComponent(typeof(Image))]
    public class SpriteStackTurntable : MonoBehaviour
    {
        [Header("Slice Source")]
        [SerializeField] private Texture2D sliceStrip;
        [SerializeField] private int sliceCount = 16;
        [SerializeField] private int layerRepeats = 1;

        [Header("Render Output")]
        [SerializeField] private int canvasPadding = 12;
        [SerializeField] private int subScale = 4;
        [SerializeField] private bool shadeNormals = true;

        [Header("Camera / Turntable")]
        [Range(-90f, 90f)] [SerializeField] private float pitchDeg = 35f;
        [SerializeField] private float yawDeg = 28f;
        [SerializeField] private float autoSpinSpeedDegPerSec = 36f;

        private Image _image;
        private VoxelGrid _grid;
        private PixelCanvas _canvas;
        private float _renderedPitch = float.NaN;
        private float _renderedYaw = float.NaN;

        public VoxelGrid Grid => _grid;
        public PixelCanvas Canvas => _canvas;

        public float PitchDeg
        {
            get => pitchDeg;
            set => pitchDeg = Mathf.Clamp(value, -90f, 90f);
        }

        public float YawDeg
        {
            get => yawDeg;
            set => yawDeg = value;
        }

        void Awake()
        {
            RebuildFromSliceStrip();
            RenderIfDirty(true);
        }

        void OnDestroy()
        {
            _canvas?.Dispose();
            _canvas = null;
        }

        void Update()
        {
            if (Mathf.Abs(autoSpinSpeedDegPerSec) > 0.001f)
                yawDeg = (yawDeg + autoSpinSpeedDegPerSec * Time.deltaTime) % 360f;

            RenderIfDirty(false);
        }

        /// <summary>在執行期替換新的體素模型（可為 Visual Hull 或 slice 條帶建立）。</summary>
        public void SetGrid(VoxelGrid grid)
        {
            _grid = grid;
            RebuildCanvasForGrid();
            RenderIfDirty(true);
        }

        public void RebuildFromSliceStrip()
        {
            if (sliceStrip == null || sliceCount <= 0)
                return;
            _grid = SliceStackBuilder.FromSliceStrip(sliceStrip, sliceCount, layerRepeats);
            RebuildCanvasForGrid();
        }

        void RebuildCanvasForGrid()
        {
            _canvas?.Dispose();
            _canvas = null;
            if (_grid == null)
                return;

            int maxDim = Mathf.CeilToInt(Mathf.Sqrt(_grid.Width * _grid.Width + _grid.Depth * _grid.Depth + _grid.Height * _grid.Height));
            int size = Mathf.Max(16, maxDim + Mathf.Max(0, canvasPadding));
            _canvas = new PixelCanvas(size, size, subScale, 16f, name + "_SpriteStack");

            if (_image == null)
                _image = GetComponent<Image>();
            if (_image != null)
            {
                _image.sprite = _canvas.Sprite;
                _image.preserveAspect = true;
            }
            _renderedPitch = float.NaN;
            _renderedYaw = float.NaN;
        }

        public void RenderIfDirty(bool force)
        {
            if (_grid == null || _canvas == null)
                return;
            if (!force && Mathf.Approximately(_renderedPitch, pitchDeg) && Mathf.Approximately(_renderedYaw, yawDeg))
                return;

            _renderedPitch = pitchDeg;
            _renderedYaw = yawDeg;

            _canvas.Clear();
            VoxelDdaRenderer.Render(_grid, _canvas, pitchDeg, yawDeg, new VoxelDdaRenderer.RenderOptions
            {
                ShadeDirectVoxelNormals = shadeNormals
            });
            _canvas.Apply();
        }
    }
}
