using System.Windows;
using System.Windows.Media;
using PixelSandbox2D.Core;
using PixelSandbox2D.Rendering;

namespace PixelSandbox2D.UI
{
    /// <summary>
    /// 专用于高帧率代码绘制的游戏画布控件（适配高分屏 DPI 缩放，无外部图片或引擎依赖）。
    /// </summary>
    internal sealed class GameViewportCanvas : FrameworkElement
    {
        private readonly GameRenderer _renderer = new GameRenderer();
        private SandboxGameEngine _engine;

        public GameViewportCanvas()
        {
            ClipToBounds = true;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
        }

        public void BindEngine(SandboxGameEngine engine)
        {
            _engine = engine;
            InvalidateVisual();
        }

        public void RequestRedraw()
        {
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);

            double width = ActualWidth;
            double height = ActualHeight;
            if (width <= 1.0 || height <= 1.0)
            {
                return;
            }

            if (_engine == null)
            {
                drawingContext.DrawRectangle(Brushes.Black, null, new Rect(0.0, 0.0, width, height));
                return;
            }

            double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            _renderer.Render(drawingContext, _engine, width, height, pixelsPerDip);
        }
    }
}
