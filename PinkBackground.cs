using System.Drawing.Drawing2D;

namespace YMH219_Chatbot
{
    // Pencerenin arka planını çizer: ortası pembe parlayan yumuşak bir zemin,
    // üzerinde serpiştirilmiş küçük kurdeleler, çiçekler ve parıltılar.
    // Resim dosyası kullanılmaz; her şey kodla (GDI+) çizilir.
    public static class PinkBackground
    {
        private static readonly Color EdgeColor = Color.FromArgb(254, 249, 251);   // Kenarlar: neredeyse beyaz
        private static readonly Color CenterColor = Color.FromArgb(249, 210, 220); // Orta: pudra pembe
        private static readonly Color BowColor = Color.FromArgb(225, 120, 140);
        private static readonly Color PetalColor = Color.FromArgb(170, 245, 160, 180);

        // Verilen boyutta arka plan resmi üretir (bir kez çizilip saklanır, her seferinde yeniden çizilmez)
        public static Bitmap Create(Size size)
        {
            int width = Math.Max(1, size.Width);
            int height = Math.Max(1, size.Height);

            Bitmap bitmap = new Bitmap(width, height);
            using Graphics g = Graphics.FromImage(bitmap);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            DrawGlow(g, width, height);

            // Sabit tohum (seed): her açılışta aynı desen çıksın
            Random random = new Random(2026);
            DrawSparkles(g, width, height, random);
            DrawDecorations(g, width, height, random);

            return bitmap;
        }

        // Ortadan kenarlara doğru pembeden beyaza yumuşak geçiş
        private static void DrawGlow(Graphics g, int width, int height)
        {
            g.Clear(EdgeColor);

            RectangleF area = new RectangleF(-width * 0.2f, -height * 0.3f, width * 1.4f, height * 1.6f);
            using GraphicsPath path = new GraphicsPath();
            path.AddEllipse(area);

            using PathGradientBrush brush = new PathGradientBrush(path)
            {
                CenterPoint = new PointF(width * 0.55f, height * 0.5f),
                CenterColor = CenterColor,
                SurroundColors = new[] { EdgeColor }
            };
            g.FillRectangle(brush, 0, 0, width, height);
        }

        // Küçük, yarı saydam parıltı noktaları
        private static void DrawSparkles(Graphics g, int width, int height, Random random)
        {
            for (int i = 0; i < 260; i++)
            {
                float x = random.Next(width);
                float y = random.Next(height);
                float size = 1f + (float)random.NextDouble() * 1.8f;
                int alpha = random.Next(50, 150);

                using SolidBrush dot = new SolidBrush(Color.FromArgb(alpha, 230, 140, 160));
                g.FillEllipse(dot, x, y, size, size);
            }
        }

        // Kurdeleleri ve çiçekleri ızgaraya yakın ama düzensiz yerleştirir (eşit dağılsın, sıralı görünmesin)
        private static void DrawDecorations(Graphics g, int width, int height, Random random)
        {
            const int step = 105;

            for (int y = 25; y < height; y += step)
            {
                for (int x = 25; x < width; x += step)
                {
                    float px = x + random.Next(-30, 31);
                    float py = y + random.Next(-30, 31);
                    float angle = random.Next(-35, 36);

                    if (random.Next(3) == 0)
                        DrawFlower(g, px, py, angle);
                    else
                        DrawBow(g, px, py, angle);
                }
            }
        }

        // Küçük kurdele: iki halka + iki uç + ortada düğüm
        private static void DrawBow(Graphics g, float x, float y, float angle)
        {
            GraphicsState state = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform(angle);

            using Pen pen = new Pen(BowColor, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawEllipse(pen, -11, -5, 10, 8);   // Sol halka
            g.DrawEllipse(pen, 1, -5, 10, 8);     // Sağ halka
            g.DrawLine(pen, -1, 1, -6, 11);       // Sol uç
            g.DrawLine(pen, 1, 1, 6, 11);         // Sağ uç

            using SolidBrush knot = new SolidBrush(BowColor);
            g.FillEllipse(knot, -2.5f, -2f, 5, 5); // Düğüm

            g.Restore(state);
        }

        // Küçük çiçek: merkez etrafında 5 yaprak
        private static void DrawFlower(Graphics g, float x, float y, float angle)
        {
            GraphicsState state = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform(angle);

            using SolidBrush petal = new SolidBrush(PetalColor);
            for (int i = 0; i < 5; i++)
            {
                g.FillEllipse(petal, -3.5f, -11f, 7, 10); // Yukarı bakan yaprak
                g.RotateTransform(72);                    // 360 / 5 = 72 derece döndürüp sıradakini çiz
            }

            using SolidBrush center = new SolidBrush(Color.FromArgb(255, 225, 150));
            g.FillEllipse(center, -3, -3, 6, 6);

            g.Restore(state);
        }
    }
}
