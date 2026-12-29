using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace LidGuard
{
    internal static class TrayIconFactory
    {
        /// <summary>
        /// Renders a crisp, DPI-native small indicator dot via 4x supersampling so it never
        /// upscales blurrily on 125%-200% Windows 11 displays.
        /// </summary>
        public static Icon CreateStatusDotIcon(bool active)
        {
            int size = GetNativeSmallIconSize();
            using (Bitmap finalBmp = RenderStatusDotBitmap(size, active))
            {
                IntPtr hIcon = finalBmp.GetHicon();
                try
                {
                    return (Icon)Icon.FromHandle(hIcon).Clone();
                }
                finally
                {
                    NativeMethods.DestroyIcon(hIcon);
                }
            }
        }

        public static int GetNativeSmallIconSize()
        {
            try
            {
                uint dpi = NativeMethods.GetDpiForSystem();
                if (dpi >= 96)
                {
                    int metric = NativeMethods.GetSystemMetricsForDpi(NativeMethods.SM_CXSMICON, dpi);
                    if (metric >= 16 && metric <= 64) return metric;
                }
            }
            catch
            {
                // Older Windows fallback
            }
            int fallback = System.Windows.Forms.SystemInformation.SmallIconSize.Width;
            return Math.Max(16, Math.Min(64, fallback));
        }

        public static Bitmap RenderStatusDotBitmap(int targetSize, bool active)
        {
            const int scale = 4;
            int hiSize = targetSize * scale;

            using (Bitmap hiBmp = new Bitmap(hiSize, hiSize, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(hiBmp))
                {
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.Clear(Color.Transparent);

                    float center = hiSize / 2.0f;
                    // Compact indicator dot (~38% of icon canvas) for a subtle, refined tray look.
                    float coreDiameter = hiSize * (active ? 0.38f : 0.34f);
                    float coreRadius = coreDiameter / 2.0f;
                    RectangleF coreRect = new RectangleF(center - coreRadius, center - coreRadius, coreDiameter, coreDiameter);

                    if (active)
                    {
                        // Subtle translucent cyan-blue halo
                        float haloDiameter = hiSize * 0.62f;
                        float haloRadius = haloDiameter / 2.0f;
                        RectangleF haloRect = new RectangleF(center - haloRadius, center - haloRadius, haloDiameter, haloDiameter);
                        using (GraphicsPath haloPath = new GraphicsPath())
                        {
                            haloPath.AddEllipse(haloRect);
                            using (PathGradientBrush haloBrush = new PathGradientBrush(haloPath))
                            {
                                haloBrush.CenterColor = Color.FromArgb(92, 56, 189, 248);
                                haloBrush.SurroundColors = new[] { Color.FromArgb(0, 56, 189, 248) };
                                g.FillEllipse(haloBrush, haloRect);
                            }
                        }

                        // Crisp Windows 11 sky-cyan LED core with soft depth gradient
                        using (LinearGradientBrush coreBrush = new LinearGradientBrush(
                            coreRect,
                            Color.FromArgb(255, 118, 214, 255),
                            Color.FromArgb(255, 36, 168, 240),
                            LinearGradientMode.ForwardDiagonal))
                        {
                            g.FillEllipse(coreBrush, coreRect);
                        }

                        // Fine crisp edge ring for readability on both light and dark taskbars
                        using (Pen edgePen = new Pen(Color.FromArgb(140, 12, 115, 178), scale * 0.6f))
                        {
                            g.DrawEllipse(edgePen, coreRect);
                        }
                    }
                    else
                    {
                        // Understated muted cool-gray dot when idle
                        using (SolidBrush idleBrush = new SolidBrush(Color.FromArgb(185, 148, 163, 184)))
                        {
                            g.FillEllipse(idleBrush, coreRect);
                        }

                        using (Pen edgePen = new Pen(Color.FromArgb(130, 71, 85, 105), scale * 0.6f))
                        {
                            g.DrawEllipse(edgePen, coreRect);
                        }
                    }
                }

                Bitmap output = new Bitmap(targetSize, targetSize, PixelFormat.Format32bppArgb);
                using (Graphics gOut = Graphics.FromImage(output))
                {
                    gOut.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    gOut.SmoothingMode = SmoothingMode.HighQuality;
                    gOut.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    gOut.CompositingQuality = CompositingQuality.HighQuality;
                    gOut.Clear(Color.Transparent);
                    gOut.DrawImage(hiBmp, new Rectangle(0, 0, targetSize, targetSize), new Rectangle(0, 0, hiSize, hiSize), GraphicsUnit.Pixel);
                }
                return output;
            }
        }
    }
}
