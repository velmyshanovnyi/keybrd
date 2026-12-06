using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Keybrd.Controls
{
    /// <summary>
    /// Малюнок двох рук: наявний палець — суцільний, відсутній — лише пунктир на його місці. Клік перемикає палець.
    /// Для жарту (пасхалка) пальців на руці може бути більше: 5 — людина, 6 — Марс, 7 — Юпітер, 8 — Сатурн;
    /// тоді під руками малюється й розкладка клавіатури, розбита між усіма пальцями.
    /// </summary>
    public sealed class HandsView : FrameworkElement
    {
        private int perHand = 4;   // пальців без великого
        private bool[] left = new bool[5], right = new bool[5];   // порядок на екрані: ліва — від мізинця до великого, права — від великого до мізинця
        private readonly Rect[] leftRects = new Rect[9], rightRects = new Rect[9];

        public event Action Changed;
        public bool Editable = true;

        public int PerHand
        {
            get => perHand;
            set { value = Math.Max(4, Math.Min(7, value)); if (value == perHand && left.Length == value + 1) return; perHand = value; left = new bool[value + 1]; right = new bool[value + 1]; for (int i = 0; i <= value; i++) left[i] = right[i] = true; InvalidateMeasure(); InvalidateVisual(); }
        }

        public bool Get(char side, int i) => (side == 'L' ? left : right)[i];
        public void Set(char side, int i, bool on) { (side == 'L' ? left : right)[i] = on; InvalidateVisual(); }

        protected override Size MeasureOverride(Size s) => new Size(double.IsInfinity(s.Width) ? 600 : s.Width, perHand > 4 ? 235 : 150);

        private Brush Fill => (Brush)(TryFindResource("AccentBrush") ?? new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF)));
        private static readonly Color[] Palette = { Colors.OrangeRed, Colors.Orange, Colors.Gold, Colors.YellowGreen, Colors.MediumSeaGreen, Colors.Turquoise, Colors.DeepSkyBlue, Colors.MediumPurple, Colors.HotPink, Colors.Salmon, Colors.Khaki, Colors.CadetBlue, Colors.Plum, Colors.Silver, Colors.Tan, Colors.LightSkyBlue };

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
            double handW = (ActualWidth - 40) / 2;
            DrawHand(dc, 0, handW, left, leftRects, true);
            DrawHand(dc, handW + 40, handW, right, rightRects, false);
            if (perHand > 4) DrawKeys(dc);
        }

        private void DrawHand(DrawingContext dc, double x0, double w, bool[] on, Rect[] rects, bool isLeft)
        {
            int n = perHand, cells = n + 1;
            double cw = w / cells, fw = cw * 0.8;
            var stroke = new Pen(new SolidColorBrush(Color.FromRgb(0x8A, 0x8A, 0x8A)), 1.5);
            var dash = new Pen(stroke.Brush, 1.5) { DashStyle = DashStyles.Dash };
            var solid = new Pen(Fill, 1.5);
            var fill = Fill.Clone(); fill.Opacity = 0.35;

            for (int i = 0; i < cells; i++)
            {
                bool thumb = isLeft ? i == n : i == 0;
                int k = thumb ? -1 : (isLeft ? i : n - i);   // номер пальця від мізинця (0) до вказівного (n-1)
                double h, top;
                if (thumb) { h = 44; top = 52; }
                else { h = Math.Max(40, 74 - 9 * Math.Abs(k - (n - 1.6))); top = 100 - 24 - h + 24 - 0; top = 78 - h; }
                var r = new Rect(x0 + i * cw + (cw - fw) / 2, top, fw, h);
                rects[i] = r;
                if (on[i]) dc.DrawRoundedRectangle(fill, solid, r, 8, 8);
                else dc.DrawRoundedRectangle(null, dash, r, 8, 8);
            }
            // Долоня: суцільна, якщо хоч один палець є.
            var palm = new Rect(x0 + 2, 82, w - 4, 62);
            dc.DrawRoundedRectangle(null, stroke, palm, 14, 14);
        }

        private void DrawKeys(DrawingContext dc)
        {
            int total = perHand * 2, cols = 12, rows = 3;
            double kw = Math.Min(40, (ActualWidth - 20) / cols), kh = 20, x0 = (ActualWidth - kw * cols) / 2, y0 = 160;
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    int f = Math.Min(total - 1, (int)((c + 0.5) * total / cols));
                    // Чи є цей палець: ліва рука — від мізинця (0), права — від вказівного.
                    bool have = f < perHand ? left[f] : right[f - perHand + 1];
                    var col = Palette[f % Palette.Length]; var b = new SolidColorBrush(col) { Opacity = have ? 0.85 : 0.12 };
                    dc.DrawRoundedRectangle(b, null, new Rect(x0 + c * kw + 1, y0 + r * (kh + 3) + (r == 1 ? 6 : r == 2 ? 12 : 0), kw - 2, kh), 4, 4);
                }
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (!Editable) return;
            var p = e.GetPosition(this);
            for (int i = 0; i <= perHand; i++)
            {
                if (leftRects[i].Contains(p)) { left[i] = !left[i]; break; }
                if (rightRects[i].Contains(p)) { right[i] = !right[i]; break; }
            }
            InvalidateVisual();
            Changed?.Invoke();
        }
    }
}
