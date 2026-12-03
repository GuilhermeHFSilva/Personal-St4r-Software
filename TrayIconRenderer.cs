using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace RedragonM917Pro
{
    public static class TrayIconRenderer
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static Icon CreateBatteryIcon(int percent, bool online, bool charging, int lowThreshold)
        {
            const int size = 32;
            using (var bmp = new Bitmap(size, size))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);

                Color accent;
                string text;

                if (!online || percent < 0)
                {
                    accent = Color.FromArgb(140, 145, 155);
                    text = percent >= 0 ? percent.ToString() : "--";
                }
                else if (charging)
                {
                    accent = Color.FromArgb(56, 189, 248); // Sky cyan
                    text = percent >= 100 ? "100" : percent.ToString();
                }
                else if (percent <= lowThreshold)
                {
                    accent = Color.FromArgb(239, 68, 68);  // Red alert
                    text = percent.ToString();
                }
                else if (percent <= 45)
                {
                    accent = Color.FromArgb(245, 158, 11); // Amber
                    text = percent.ToString();
                }
                else
                {
                    accent = Color.FromArgb(34, 197, 94);  // Green
                    text = percent >= 100 ? "100" : percent.ToString();
                }

                // Rounded dark background card
                using (var bgBrush = new SolidBrush(Color.FromArgb(245, 22, 24, 30)))
                using (var borderPen = new Pen(accent, 2.2f))
                using (var path = RoundedRect(new Rectangle(1, 1, size - 3, size - 3), 6))
                {
                    g.FillPath(bgBrush, path);
                    g.DrawPath(borderPen, path);
                }

                // Bottom charge bar inside icon
                if (online && percent >= 0)
                {
                    int barMaxW = size - 8;
                    int barW = Math.Max(2, (int)Math.Round(barMaxW * (percent / 100.0)));
                    using (var track = new SolidBrush(Color.FromArgb(55, 60, 70)))
                    using (var fill = new SolidBrush(accent))
                    {
                        g.FillRectangle(track, 4, size - 6, barMaxW, 3);
                        g.FillRectangle(fill, 4, size - 6, barW, 3);
                    }
                }

                // Crisp percentage text
                float fontSize = (text.Length >= 3) ? 10.5f : 13.5f;
                using (var font = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var txtBrush = new SolidBrush(online ? Color.White : Color.FromArgb(180, 185, 195)))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(text, font, txtBrush, new RectangleF(0, 1, size, size - 7), sf);
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (var tmp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)tmp.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        private static GraphicsPath RoundedRect(Rectangle r, int radius)
        {
            var gp = new GraphicsPath();
            int d = radius * 2;
            gp.AddArc(r.X, r.Y, d, d, 180, 90);
            gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            gp.CloseFigure();
            return gp;
        }
    }
}
