using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TouchpadSwitch
{
    /// <summary>自绘界面共用的小部件与绘图工具。</summary>
    internal static class Ui
    {
        public static readonly Color Bg = Color.FromArgb(244, 246, 251);
        public static readonly Color Ink = Color.FromArgb(15, 23, 42);
        public static readonly Color Muted = Color.FromArgb(100, 116, 139);
        public static readonly Color Subtle = Color.FromArgb(148, 163, 184);
        public static readonly Color Line = Color.FromArgb(226, 232, 240);
        public static readonly Color Blue = Color.FromArgb(37, 99, 235);
        public static readonly Color BlueHover = Color.FromArgb(29, 78, 216);
        public static readonly Color BlueSoft = Color.FromArgb(219, 234, 254);
        public static readonly Color Green = Color.FromArgb(5, 150, 105);
        public static readonly Color GreenHover = Color.FromArgb(4, 120, 87);
        public static readonly Color Amber = Color.FromArgb(217, 119, 6);
        public static readonly Color AmberSoft = Color.FromArgb(254, 243, 199);
        public static readonly Color GraySoft = Color.FromArgb(226, 232, 240);
        public static readonly Color DisabledBg = Color.FromArgb(203, 213, 225);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            if (radius <= 0f)
            {
                path.AddRectangle(r);
                return path;
            }
            float d = radius * 2f;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            path.AddArc(r.X, r.Y, d, d, 180f, 90f);
            path.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            path.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        /// <summary>在圆形底色中央画一个触控板图形。slashed 为 true 时叠加斜杠表示已停用。</summary>
        public static void DrawTouchpadGlyph(Graphics g, RectangleF circle, Color color, Color soft, bool slashed)
        {
            float s = circle.Width;
            float cx = circle.X + s / 2f;
            float cy = circle.Y + s / 2f;
            float w = s * 0.50f;
            float h = s * 0.38f;
            RectangleF pad = new RectangleF(cx - w / 2f, cy - h / 2f - s * 0.02f, w, h);
            float stroke = Math.Max(2.4f, s * 0.05f);

            using (GraphicsPath path = RoundRect(pad, w * 0.20f))
            using (Pen pen = new Pen(color, stroke))
            {
                pen.LineJoin = LineJoin.Round;
                g.DrawPath(pen, path);
            }

            float bw = w * 0.36f;
            float bh = Math.Max(2f, s * 0.05f);
            RectangleF button = new RectangleF(cx - bw / 2f, pad.Bottom - h * 0.32f, bw, bh);
            using (GraphicsPath path = RoundRect(button, bh / 2f))
            using (SolidBrush brush = new SolidBrush(color))
            {
                g.FillPath(brush, path);
            }

            if (slashed)
            {
                float off = s * 0.23f;
                using (Pen halo = new Pen(soft, s * 0.14f))
                {
                    halo.StartCap = LineCap.Round;
                    halo.EndCap = LineCap.Round;
                    g.DrawLine(halo, cx - off, cy - off, cx + off, cy + off);
                }
                using (Pen pen = new Pen(color, Math.Max(2.4f, s * 0.055f)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawLine(pen, cx - off, cy - off, cx + off, cy + off);
                }
            }
        }

        /// <summary>生成 32x32 托盘/窗口小图标，颜色随状态变化。</summary>
        public static Icon CreateTrayIcon(TouchpadState state)
        {
            Color accent = Blue;
            if (state == TouchpadState.Disabled || state == TouchpadState.Problem) accent = Amber;
            else if (state == TouchpadState.NotFound) accent = Subtle;

            Bitmap bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
            try
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.Clear(Color.Transparent);

                    using (GraphicsPath path = RoundRect(new RectangleF(0.5f, 0.5f, 31f, 31f), 8f))
                    using (SolidBrush brush = new SolidBrush(accent))
                    {
                        g.FillPath(brush, path);
                    }

                    using (GraphicsPath path = RoundRect(new RectangleF(8f, 7.5f, 16f, 13f), 3f))
                    using (Pen pen = new Pen(Color.White, 2.2f))
                    {
                        pen.LineJoin = LineJoin.Round;
                        g.DrawPath(pen, path);
                    }
                    using (SolidBrush brush = new SolidBrush(Color.White))
                    using (GraphicsPath path = RoundRect(new RectangleF(12.4f, 16.6f, 7.2f, 1.8f), 0.9f))
                    {
                        g.FillPath(brush, path);
                    }

                    if (state == TouchpadState.Disabled)
                    {
                        using (Pen halo = new Pen(accent, 5.2f))
                        {
                            halo.StartCap = LineCap.Round;
                            halo.EndCap = LineCap.Round;
                            g.DrawLine(halo, 7f, 25f, 25f, 7f);
                        }
                        using (Pen slash = new Pen(Color.White, 2.4f))
                        {
                            slash.StartCap = LineCap.Round;
                            slash.EndCap = LineCap.Round;
                            g.DrawLine(slash, 7f, 25f, 25f, 7f);
                        }
                    }
                }

                IntPtr h = bmp.GetHicon();
                try
                {
                    using (Icon temp = Icon.FromHandle(h))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(h);
                }
            }
            finally
            {
                bmp.Dispose();
            }
        }
    }

    /// <summary>圆角白色卡片容器。</summary>
    internal sealed class CardPanel : Panel
    {
        public int Radius = 18;
        public Color FillColor = Color.White;
        public Color StrokeColor = Color.FromArgb(226, 232, 240);

        public CardPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.White;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (Parent != null) e.Graphics.Clear(Parent.BackColor);
            else base.OnPaintBackground(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float s = DeviceDpi / 96f;
            RectangleF r = new RectangleF(0.5f * s, 0.5f * s, Width - 1.5f * s, Height - 1.5f * s);
            using (GraphicsPath path = Ui.RoundRect(r, Radius * s))
            using (SolidBrush brush = new SolidBrush(FillColor))
            {
                e.Graphics.FillPath(brush, path);
            }
            using (GraphicsPath path = Ui.RoundRect(r, Radius * s))
            using (Pen pen = new Pen(StrokeColor, 1f * s))
            {
                e.Graphics.DrawPath(pen, path);
            }
            base.OnPaint(e);
        }
    }

    /// <summary>两端为半圆的胶囊形主按钮，带悬停变色。</summary>
    internal sealed class RoundedButton : Button
    {
        private bool _hover;
        private Color _hoverBack = Color.Empty;

        public RoundedButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            ForeColor = Color.White;
            Cursor = Cursors.Hand;
        }

        public void SetColors(Color normal, Color hover)
        {
            BackColor = normal;
            _hoverBack = hover;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Ui.Bg);
            Color fill = Enabled && _hover && !_hoverBack.IsEmpty ? _hoverBack : BackColor;
            RectangleF r = new RectangleF(0f, 0f, Width - 1f, Height - 1f);
            using (GraphicsPath path = Ui.RoundRect(r, r.Height / 2f))
            using (SolidBrush brush = new SolidBrush(fill))
            {
                g.FillPath(brush, path);
            }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width, Height), ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            Invalidate();
            base.OnTextChanged(e);
        }
    }
}
