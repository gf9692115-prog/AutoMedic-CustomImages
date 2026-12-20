using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;

[assembly: AssemblyTitle("Auto Medic (Custom Images)")]
[assembly: AssemblyDescription("Auto Medic - Custom Image Edition (English)")]
[assembly: AssemblyProduct("Auto Medic")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace AutoMedic
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            NativeWin32.EnableDpiAwareness();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    static class NativeWin32
    {
        public const int WM_HOTKEY = 0x0312;
        public const uint MOD_NONE = 0x0000;
        public const uint VK_F8 = 0x77;
        public const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        public const uint MOUSEEVENTF_LEFTUP = 0x0004;

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetCursorPos(int x, int y);

        [DllImport("user32.dll")]
        public static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("shcore.dll")]
        private static extern int SetProcessDpiAwareness(int awareness);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        public static void EnableDpiAwareness()
        {
            try
            {
                SetProcessDpiAwareness(2);
            }
            catch
            {
                try
                {
                    SetProcessDPIAware();
                }
                catch
                {
                }
            }
        }

        public static bool IsKeyDown(int vk)
        {
            return (GetAsyncKeyState(vk) & 0x8000) != 0;
        }

        public static bool ClickAt(int x, int y, Random rng)
        {
            int targetX = x + rng.Next(-2, 3);
            int targetY = y + rng.Next(-2, 3);
            if (!SetCursorPos(targetX, targetY))
                return false;

            Thread.Sleep(15);
            mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
            Thread.Sleep(rng.Next(32, 58));
            mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
            return true;
        }
    }

    sealed class Pixels
    {
        public int Width { get; private set; }
        public int Height { get; private set; }
        public byte[] Data { get; private set; }

        private Pixels(int width, int height, byte[] data)
        {
            Width = width;
            Height = height;
            Data = data;
        }

        public static Pixels FromBitmap(Bitmap source)
        {
            if (source == null)
                throw new ArgumentNullException("source");

            int width = source.Width;
            int height = source.Height;
            Bitmap bmp = null;
            bool ownsBmp = false;

            try
            {
                if (source.PixelFormat == PixelFormat.Format24bppRgb)
                {
                    bmp = source;
                }
                else
                {
                    bmp = new Bitmap(width, height, PixelFormat.Format24bppRgb);
                    ownsBmp = true;
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.DrawImageUnscaled(source, 0, 0);
                    }
                }

                Rectangle rect = new Rectangle(0, 0, width, height);
                BitmapData bd = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                try
                {
                    int absStride = Math.Abs(bd.Stride);
                    int rowBytes = width * 3;
                    byte[] data = new byte[rowBytes * height];

                    if (absStride == rowBytes && bd.Stride > 0)
                    {
                        Marshal.Copy(bd.Scan0, data, 0, data.Length);
                    }
                    else
                    {
                        for (int y = 0; y < height; y++)
                        {
                            IntPtr rowPtr = IntPtr.Add(bd.Scan0, y * bd.Stride);
                            Marshal.Copy(rowPtr, data, y * rowBytes, rowBytes);
                        }
                    }

                    return new Pixels(width, height, data);
                }
                finally
                {
                    bmp.UnlockBits(bd);
                }
            }
            finally
            {
                if (ownsBmp && bmp != null)
                    bmp.Dispose();
            }
        }

        public static Pixels FromBytes(byte[] imageBytes)
        {
            using (MemoryStream ms = new MemoryStream(imageBytes))
            using (Bitmap bmp = new Bitmap(ms))
            {
                return FromBitmap(bmp);
            }
        }
    }

    struct SamplePoint
    {
        public int X;
        public int Y;
        public byte B;
        public byte G;
        public byte R;
    }

    sealed class Target
    {
        public const int MinDimension = 12;
        public const int MaxDimension = 1024;

        public string Name { get; private set; }
        public Pixels Image { get; private set; }
        public SamplePoint[] Anchors { get; private set; }
        public SamplePoint[] Samples { get; private set; }

        public Target(string name, Pixels image)
        {
            if (image == null)
                throw new ArgumentNullException("image");

            if (image.Width < MinDimension || image.Height < MinDimension)
                throw new ArgumentException("Image is too small. Please use a screenshot of at least 12 × 12 pixels.");

            if (image.Width > MaxDimension || image.Height > MaxDimension)
                throw new ArgumentException("Image is too large. Please capture only the icon or button area (max 1024 pixels per side).");

            ValidateNotSolidColor(image);

            Name = string.IsNullOrEmpty(name) ? "Untitled.png" : name;
            Image = image;
            Samples = BuildSampleGrid(image);
            Anchors = BuildAnchors(image);
        }

        public static void ValidateNotSolidColor(Pixels px)
        {
            int stepX = Math.Max(1, px.Width / 24);
            int stepY = Math.Max(1, px.Height / 24);
            long sumR = 0, sumG = 0, sumB = 0;
            int count = 0;
            int stride = px.Width * 3;
            byte[] data = px.Data;

            for (int y = 0; y < px.Height; y += stepY)
            {
                int rowOff = y * stride;
                for (int x = 0; x < px.Width; x += stepX)
                {
                    int idx = rowOff + x * 3;
                    sumB += data[idx];
                    sumG += data[idx + 1];
                    sumR += data[idx + 2];
                    count++;
                }
            }

            if (count == 0)
                throw new ArgumentException("Invalid image data.");

            double avgB = (double)sumB / count;
            double avgG = (double)sumG / count;
            double avgR = (double)sumR / count;
            double diffSum = 0.0;

            for (int y = 0; y < px.Height; y += stepY)
            {
                int rowOff = y * stride;
                for (int x = 0; x < px.Width; x += stepX)
                {
                    int idx = rowOff + x * 3;
                    diffSum += Math.Abs(data[idx] - avgB)
                             + Math.Abs(data[idx + 1] - avgG)
                             + Math.Abs(data[idx + 2] - avgR);
                }
            }

            double avgDiff = diffSum / (count * 3.0);
            if (avgDiff < 4.5)
                throw new ArgumentException("Image is nearly a solid color and may cause false matches. Please capture a button with text or a distinct pattern.");
        }

        private static SamplePoint[] BuildSampleGrid(Pixels px)
        {
            int cols = Math.Min(px.Width, 20);
            int rows = Math.Min(px.Height, 20);
            List<SamplePoint> list = new List<SamplePoint>(cols * rows);
            int stride = px.Width * 3;
            byte[] data = px.Data;

            for (int r = 0; r < rows; r++)
            {
                int y = (int)((r + 0.5) * px.Height / rows);
                if (y >= px.Height) y = px.Height - 1;
                int rowOff = y * stride;

                for (int c = 0; c < cols; c++)
                {
                    int x = (int)((c + 0.5) * px.Width / cols);
                    if (x >= px.Width) x = px.Width - 1;
                    int idx = rowOff + x * 3;

                    SamplePoint pt = new SamplePoint
                    {
                        X = x,
                        Y = y,
                        B = data[idx],
                        G = data[idx + 1],
                        R = data[idx + 2]
                    };
                    list.Add(pt);
                }
            }

            return list.ToArray();
        }

        private static SamplePoint[] BuildAnchors(Pixels px)
        {
            int stride = px.Width * 3;
            byte[] data = px.Data;
            int minX = px.Width >= 16 ? 2 : 0;
            int maxX = px.Width >= 16 ? px.Width - 2 : px.Width;
            int minY = px.Height >= 16 ? 2 : 0;
            int maxY = px.Height >= 16 ? px.Height - 2 : px.Height;

            long sumB = 0, sumG = 0, sumR = 0;
            int count = 0;
            int stepX = Math.Max(1, (maxX - minX) / 16);
            int stepY = Math.Max(1, (maxY - minY) / 16);

            for (int y = minY; y < maxY; y += stepY)
            {
                int rowOff = y * stride;
                for (int x = minX; x < maxX; x += stepX)
                {
                    int idx = rowOff + x * 3;
                    sumB += data[idx];
                    sumG += data[idx + 1];
                    sumR += data[idx + 2];
                    count++;
                }
            }

            int avgB = count > 0 ? (int)(sumB / count) : 128;
            int avgG = count > 0 ? (int)(sumG / count) : 128;
            int avgR = count > 0 ? (int)(sumR / count) : 128;

            List<SamplePoint> anchors = new List<SamplePoint>(12);
            const int gridCols = 4;
            const int gridRows = 3;

            for (int gr = 0; gr < gridRows; gr++)
            {
                int y0 = minY + (maxY - minY) * gr / gridRows;
                int y1 = minY + (maxY - minY) * (gr + 1) / gridRows;
                if (y1 <= y0) y1 = y0 + 1;

                for (int gc = 0; gc < gridCols; gc++)
                {
                    int x0 = minX + (maxX - minX) * gc / gridCols;
                    int x1 = minX + (maxX - minX) * (gc + 1) / gridCols;
                    if (x1 <= x0) x1 = x0 + 1;

                    int bestScore = -1;
                    SamplePoint bestPt = new SamplePoint();
                    int cellStepY = Math.Max(1, (y1 - y0) / 4);
                    int cellStepX = Math.Max(1, (x1 - x0) / 4);

                    for (int y = y0; y < y1; y += cellStepY)
                    {
                        int rowOff = y * stride;
                        for (int x = x0; x < x1; x += cellStepX)
                        {
                            int idx = rowOff + x * 3;
                            int score = Math.Abs(data[idx] - avgB)
                                      + Math.Abs(data[idx + 1] - avgG)
                                      + Math.Abs(data[idx + 2] - avgR);
                            if (score > bestScore)
                            {
                                bestScore = score;
                                bestPt.X = x;
                                bestPt.Y = y;
                                bestPt.B = data[idx];
                                bestPt.G = data[idx + 1];
                                bestPt.R = data[idx + 2];
                            }
                        }
                    }

                    anchors.Add(bestPt);
                }
            }

            return anchors.ToArray();
        }
    }

    static class Matcher
    {
        public static bool TryFind(
            Pixels screen,
            Target target,
            double minMatchRatio,
            int tolerance,
            CancellationToken cancel,
            out Point center,
            out double bestRatio)
        {
            center = Point.Empty;
            bestRatio = 0.0;

            int sw = screen.Width;
            int sh = screen.Height;
            int tw = target.Image.Width;
            int th = target.Image.Height;

            if (tw > sw || th > sh)
                return false;

            int maxX = sw - tw;
            int maxY = sh - th;
            int stride = sw * 3;
            byte[] sdata = screen.Data;
            SamplePoint[] anchors = target.Anchors;
            SamplePoint[] samples = target.Samples;

            int anchorCount = anchors.Length;
            int minAnchorHits = Math.Max(2, (int)Math.Floor(anchorCount * Math.Max(0.3, minMatchRatio - 0.15)));
            int maxAnchorMisses = anchorCount - minAnchorHits;

            int sampleCount = samples.Length;
            int minSampleHits = (int)Math.Ceiling(sampleCount * minMatchRatio);
            int maxSampleMisses = sampleCount - minSampleHits;

            int bestX = -1;
            int bestY = -1;
            double best = 0.0;

            for (int y = 0; y <= maxY; y += 2)
            {
                if ((y & 31) == 0)
                    cancel.ThrowIfCancellationRequested();

                for (int x = 0; x <= maxX; x += 2)
                {
                    int anchorMisses = 0;
                    for (int i = 0; i < anchorCount; i++)
                    {
                        SamplePoint a = anchors[i];
                        int idx = (y + a.Y) * stride + (x + a.X) * 3;
                        if (Math.Abs(sdata[idx] - a.B) > tolerance ||
                            Math.Abs(sdata[idx + 1] - a.G) > tolerance ||
                            Math.Abs(sdata[idx + 2] - a.R) > tolerance)
                        {
                            anchorMisses++;
                            if (anchorMisses > maxAnchorMisses)
                                break;
                        }
                    }

                    if (anchorMisses > maxAnchorMisses)
                        continue;

                    int sampleMisses = 0;
                    for (int i = 0; i < sampleCount; i++)
                    {
                        SamplePoint s = samples[i];
                        int idx = (y + s.Y) * stride + (x + s.X) * 3;
                        if (Math.Abs(sdata[idx] - s.B) > tolerance ||
                            Math.Abs(sdata[idx + 1] - s.G) > tolerance ||
                            Math.Abs(sdata[idx + 2] - s.R) > tolerance)
                        {
                            sampleMisses++;
                            if (sampleMisses > maxSampleMisses)
                                break;
                        }
                    }

                    if (sampleMisses > maxSampleMisses)
                        continue;

                    double ratio = (double)(sampleCount - sampleMisses) / sampleCount;
                    if (ratio > best)
                    {
                        best = ratio;
                        bestX = x;
                        bestY = y;
                        if (best >= 0.85)
                            break;
                    }
                }

                if (best >= 0.85)
                    break;
            }

            if (bestX < 0)
                return false;

            int refineMinX = Math.Max(0, bestX - 2);
            int refineMaxX = Math.Min(maxX, bestX + 2);
            int refineMinY = Math.Max(0, bestY - 2);
            int refineMaxY = Math.Min(maxY, bestY + 2);

            for (int y = refineMinY; y <= refineMaxY; y++)
            {
                for (int x = refineMinX; x <= refineMaxX; x++)
                {
                    int hits = 0;
                    for (int i = 0; i < sampleCount; i++)
                    {
                        SamplePoint s = samples[i];
                        int idx = (y + s.Y) * stride + (x + s.X) * 3;
                        if (Math.Abs(sdata[idx] - s.B) <= tolerance &&
                            Math.Abs(sdata[idx + 1] - s.G) <= tolerance &&
                            Math.Abs(sdata[idx + 2] - s.R) <= tolerance)
                        {
                            hits++;
                        }
                    }

                    double ratio = (double)hits / sampleCount;
                    if (ratio > best)
                    {
                        best = ratio;
                        bestX = x;
                        bestY = y;
                    }
                }
            }

            bestRatio = best;
            center = new Point(bestX + tw / 2, bestY + th / 2);
            return best >= minMatchRatio;
        }
    }

    sealed class RotationScanner
    {
        private readonly List<Target> _targets;
        private int _next;

        public int LastIndex { get; private set; }
        public int Count { get { return _targets.Count; } }

        public RotationScanner(List<Target> targets)
        {
            if (targets == null || targets.Count == 0)
                throw new ArgumentException("No targets");

            _targets = targets;
            _next = 0;
            LastIndex = 0;
        }

        public Target NextTarget(out int oneBasedIndex)
        {
            int idx = _next;
            LastIndex = idx;
            _next = (_next + 1) % _targets.Count;
            oneBasedIndex = idx + 1;
            return _targets[idx];
        }
    }

    sealed class StoredImage
    {
        public string Name { get; set; }
        public byte[] Png { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }

        public static StoredImage FromFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                throw new ArgumentException("Image file does not exist.");

            byte[] raw = File.ReadAllBytes(path);
            string name = Path.GetFileName(path);
            return FromRawBytes(name, raw);
        }

        public static StoredImage FromBitmap(string name, Bitmap bmp)
        {
            if (bmp == null)
                throw new ArgumentNullException("bmp");

            using (MemoryStream ms = new MemoryStream())
            {
                bmp.Save(ms, ImageFormat.Png);
                return FromRawBytes(name, ms.ToArray());
            }
        }

        public static StoredImage FromRawBytes(string name, byte[] raw)
        {
            if (raw == null || raw.Length == 0 || raw.Length > 8388608)
                throw new ArgumentException("Image is empty or exceeds 8 MB. Please crop to just the target button area.");

            byte[] pngBytes;
            int width;
            int height;

            using (MemoryStream inStream = new MemoryStream(raw))
            using (Bitmap bmp = new Bitmap(inStream))
            {
                width = bmp.Width;
                height = bmp.Height;
                Pixels px = Pixels.FromBitmap(bmp);
                new Target(name, px);

                using (MemoryStream outStream = new MemoryStream())
                {
                    bmp.Save(outStream, ImageFormat.Png);
                    pngBytes = outStream.ToArray();
                }
            }

            if (pngBytes.Length > 8388608)
                throw new ArgumentException("Image is empty or exceeds 8 MB. Please crop to just the target button area.");

            return new StoredImage
            {
                Name = string.IsNullOrEmpty(name) ? "Untitled.png" : name,
                Png = pngBytes,
                Width = width,
                Height = height
            };
        }

        public Target ToTarget()
        {
            return new Target(Name, Pixels.FromBytes(Png));
        }

        public Bitmap CreatePreviewBitmap()
        {
            using (MemoryStream ms = new MemoryStream(Png))
            using (Bitmap bmp = new Bitmap(ms))
            {
                return new Bitmap(bmp);
            }
        }
    }

    sealed class ImageStore
    {
        public const int MaxImages = 64;
        public const long MaxTotalBytes = 41943040;
        private const string ResourcePrefix = "AutoMedic.Targets.";

        public string FilePath { get; private set; }

        public ImageStore()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string dir = Path.Combine(localAppData, "LastZAutoMedic");
            Directory.CreateDirectory(dir);
            FilePath = Path.Combine(dir, "images-v1.xml");
        }

        public List<StoredImage> LoadOrDefault()
        {
            if (File.Exists(FilePath))
                return LoadFromXml(FilePath);
            return LoadDefaults();
        }

        public List<StoredImage> LoadDefaults()
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            string[] names = asm.GetManifestResourceNames();
            Array.Sort(names, StringComparer.OrdinalIgnoreCase);

            List<StoredImage> result = new List<StoredImage>();
            int index = 1;

            for (int i = 0; i < names.Length; i++)
            {
                string resName = names[i];
                if (!resName.StartsWith(ResourcePrefix, StringComparison.OrdinalIgnoreCase) ||
                    !resName.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                using (Stream stream = asm.GetManifestResourceStream(resName))
                {
                    if (stream == null)
                        continue;

                    using (MemoryStream ms = new MemoryStream())
                    {
                        stream.CopyTo(ms);
                        string displayName = resName.Substring(ResourcePrefix.Length);
                        if (string.IsNullOrEmpty(displayName))
                            displayName = "Default_Image_" + index + ".png";

                        result.Add(StoredImage.FromRawBytes(displayName, ms.ToArray()));
                        index++;
                    }
                }
            }

            if (result.Count == 0)
                throw new InvalidOperationException("Default images are missing or corrupted. Please re-download the application.");

            return result;
        }

        private static List<StoredImage> LoadFromXml(string path)
        {
            XmlDocument doc = new XmlDocument();
            doc.Load(path);

            XmlElement root = doc.DocumentElement;
            if (root == null || root.Name != "images")
                throw new InvalidDataException("Invalid image configuration format.");

            XmlNodeList nodes = root.SelectNodes("image");
            if (nodes == null || nodes.Count == 0)
                throw new InvalidDataException("Please add at least one image.");

            if (nodes.Count > MaxImages)
                throw new InvalidDataException("A maximum of 64 images is supported.");

            List<StoredImage> list = new List<StoredImage>(nodes.Count);
            long totalBytes = 0;

            foreach (XmlNode node in nodes)
            {
                XmlElement elem = node as XmlElement;
                if (elem == null)
                    continue;

                string name = elem.GetAttribute("name");
                byte[] raw = Convert.FromBase64String(elem.InnerText.Trim());
                totalBytes += raw.Length;
                if (totalBytes > MaxTotalBytes)
                    throw new InvalidDataException("Total image size exceeds 40 MB. Please crop or remove some images.");

                list.Add(StoredImage.FromRawBytes(name, raw));
            }

            if (list.Count == 0)
                throw new InvalidDataException("Please add at least one image.");

            return list;
        }

        public void Save(IList<StoredImage> images)
        {
            if (images == null || images.Count == 0)
                throw new ArgumentException("Please keep at least one image, or click \"Reset Defaults\".");

            if (images.Count > MaxImages)
                throw new ArgumentException("A maximum of 64 images is supported.");

            long totalBytes = 0;
            for (int i = 0; i < images.Count; i++)
                totalBytes += images[i].Png.Length;

            if (totalBytes > MaxTotalBytes)
                throw new ArgumentException("Total image size exceeds 40 MB. Please crop or remove some images.");

            string dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            string tmpPath = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            string bakPath = FilePath + ".bak";

            try
            {
                XmlWriterSettings settings = new XmlWriterSettings
                {
                    Indent = true,
                    Encoding = new UTF8Encoding(false)
                };

                using (XmlWriter writer = XmlWriter.Create(tmpPath, settings))
                {
                    writer.WriteStartDocument();
                    writer.WriteStartElement("images");
                    writer.WriteAttributeString("version", "1");

                    for (int i = 0; i < images.Count; i++)
                    {
                        StoredImage img = images[i];
                        writer.WriteStartElement("image");
                        writer.WriteAttributeString("name", img.Name);
                        writer.WriteString(Convert.ToBase64String(img.Png));
                        writer.WriteEndElement();
                    }

                    writer.WriteEndElement();
                    writer.WriteEndDocument();
                }

                if (File.Exists(FilePath))
                    File.Replace(tmpPath, FilePath, bakPath, true);
                else
                    File.Move(tmpPath, FilePath);
            }
            finally
            {
                if (File.Exists(tmpPath))
                {
                    try { File.Delete(tmpPath); } catch { }
                }
            }
        }
    }

    sealed class ScreenSnipForm : Form
    {
        private readonly Bitmap _screenBitmap;
        private Point _start;
        private Point _current;
        private bool _dragging;

        public Bitmap CapturedCrop { get; private set; }

        public ScreenSnipForm()
        {
            Rectangle bounds = Screen.PrimaryScreen.Bounds;
            _screenBitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(_screenBitmap))
            {
                g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
            }

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            TopMost = true;
            DoubleBuffered = true;
            Cursor = Cursors.Cross;
            KeyPreview = true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                Close();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right)
            {
                DialogResult = DialogResult.Cancel;
                Close();
                return;
            }

            if (e.Button == MouseButtons.Left)
            {
                _start = e.Location;
                _current = e.Location;
                _dragging = true;
                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
            {
                _current = e.Location;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!_dragging || e.Button != MouseButtons.Left)
                return;

            _dragging = false;
            Rectangle rect = GetSelectionRect();

            if (rect.Width < Target.MinDimension || rect.Height < Target.MinDimension)
            {
                MessageBox.Show(
                    this,
                    "Selection is too small. Please capture at least 12 × 12 pixels.",
                    "Notice",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                Invalidate();
                return;
            }

            if (rect.Width > Target.MaxDimension || rect.Height > Target.MaxDimension)
            {
                MessageBox.Show(
                    this,
                    "Selection is too large. Please capture only the icon or button area (max 1024 pixels per side).",
                    "Notice",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                Invalidate();
                return;
            }

            CapturedCrop = _screenBitmap.Clone(rect, PixelFormat.Format24bppRgb);
            DialogResult = DialogResult.OK;
            Close();
        }

        private Rectangle GetSelectionRect()
        {
            int x1 = Math.Min(_start.X, _current.X);
            int y1 = Math.Min(_start.Y, _current.Y);
            int x2 = Math.Max(_start.X, _current.X);
            int y2 = Math.Max(_start.Y, _current.Y);
            return new Rectangle(x1, y1, x2 - x1, y2 - y1);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.DrawImageUnscaled(_screenBitmap, 0, 0);

            using (SolidBrush dimBrush = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
            {
                g.FillRectangle(dimBrush, ClientRectangle);
            }

            if (_dragging)
            {
                Rectangle sel = GetSelectionRect();
                if (sel.Width > 0 && sel.Height > 0)
                {
                    g.DrawImage(_screenBitmap, sel, sel, GraphicsUnit.Pixel);
                    using (Pen pen = new Pen(Color.FromArgb(34, 197, 94), 2f))
                    {
                        g.DrawRectangle(pen, sel);
                    }

                    string dimText = sel.Width + " × " + sel.Height;
                    using (Font font = new Font("Segoe UI", 10f, FontStyle.Bold))
                    using (SolidBrush bgBrush = new SolidBrush(Color.FromArgb(200, 15, 23, 42)))
                    using (SolidBrush fgBrush = new SolidBrush(Color.White))
                    {
                        SizeF size = g.MeasureString(dimText, font);
                        float tx = sel.X;
                        float ty = Math.Max(48f, sel.Y - size.Height - 6f);
                        g.FillRectangle(bgBrush, tx, ty, size.Width + 8f, size.Height + 4f);
                        g.DrawString(dimText, font, fgBrush, tx + 4f, ty + 2f);
                    }
                }
            }

            using (SolidBrush barBrush = new SolidBrush(Color.FromArgb(215, 15, 23, 42)))
            using (Font tipFont = new Font("Segoe UI", 12f, FontStyle.Bold))
            using (SolidBrush tipBrush = new SolidBrush(Color.FromArgb(253, 224, 71)))
            {
                g.FillRectangle(barBrush, 0, 0, ClientSize.Width, 44);
                string tip = "Drag with the left mouse button to select the button or icon to auto-click (ESC or right-click to cancel)";
                SizeF tipSize = g.MeasureString(tip, tipFont);
                g.DrawString(tip, tipFont, tipBrush, (ClientSize.Width - tipSize.Width) / 2f, 10f);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _screenBitmap != null)
                _screenBitmap.Dispose();
            base.Dispose(disposing);
        }
    }

    sealed class ImageManagerForm : Form
    {
        private readonly ImageStore _store;
        private readonly List<StoredImage> _images;
        private readonly int _matchPercent;

        private ListBox _list;
        private PictureBox _preview;
        private Label _details;
        private Label _countLabel;
        private Button _replaceBtn;
        private Button _removeBtn;
        private Button _upBtn;
        private Button _downBtn;
        private Image _currentPreview;

        public List<StoredImage> SavedImages { get; private set; }

        public ImageManagerForm(ImageStore store, IList<StoredImage> initialImages, int matchPercent)
        {
            _store = store;
            _matchPercent = matchPercent;
            _images = new List<StoredImage>();
            if (initialImages != null)
            {
                for (int i = 0; i < initialImages.Count; i++)
                    _images.Add(initialImages[i]);
            }

            Text = "Manage Target Images";
            Font = new Font("Segoe UI", 9.5f);
            BackColor = Color.FromArgb(248, 250, 252);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(710, 444);

            BuildUi();
            RefreshList(0);
        }

        private void BuildUi()
        {
            Label hintLabel = new Label
            {
                Text = "Matched in list order. Click \"Save & Use\" after adding or replacing images.",
                ForeColor = Color.DimGray,
                UseMnemonic = false
            };
            hintLabel.SetBounds(16, 12, 678, 22);
            Controls.Add(hintLabel);

            _list = new ListBox();
            _list.SetBounds(16, 40, 340, 290);
            _list.IntegralHeight = false;
            _list.SelectedIndexChanged += (s, e) => UpdateSelectionUi();
            Controls.Add(_list);

            Panel previewPanel = new Panel
            {
                BackColor = Color.FromArgb(30, 41, 59),
                BorderStyle = BorderStyle.FixedSingle
            };
            previewPanel.SetBounds(372, 40, 322, 190);
            Controls.Add(previewPanel);

            _preview = new PictureBox
            {
                Dock = DockStyle.Fill,
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent
            };
            previewPanel.Controls.Add(_preview);

            _details = new Label
            {
                ForeColor = Color.FromArgb(51, 65, 85),
                UseMnemonic = false
            };
            _details.SetBounds(372, 238, 322, 48);
            Controls.Add(_details);

            _countLabel = new Label
            {
                ForeColor = Color.DimGray
            };
            _countLabel.SetBounds(372, 290, 322, 42);
            Controls.Add(_countLabel);

            Button addBtn = MakeButton("Add Images...", 16, 342, 104, 32);
            addBtn.Click += (s, e) => OnAddFiles();
            Controls.Add(addBtn);

            Button snipBtn = MakeButton("Screen Snip...", 126, 342, 104, 32);
            snipBtn.BackColor = Color.FromArgb(239, 246, 255);
            snipBtn.Click += (s, e) => OnScreenSnip();
            Controls.Add(snipBtn);

            _replaceBtn = MakeButton("Replace...", 236, 342, 88, 32);
            _replaceBtn.Click += (s, e) => OnReplaceSelected();
            Controls.Add(_replaceBtn);

            _removeBtn = MakeButton("Delete", 330, 342, 74, 32);
            _removeBtn.Click += (s, e) => OnRemoveSelected();
            Controls.Add(_removeBtn);

            _upBtn = MakeButton("Move Up", 410, 342, 78, 32);
            _upBtn.Click += (s, e) => OnMove(-1);
            Controls.Add(_upBtn);

            _downBtn = MakeButton("Move Down", 494, 342, 88, 32);
            _downBtn.Click += (s, e) => OnMove(1);
            Controls.Add(_downBtn);

            Button resetBtn = MakeButton("Reset Defaults", 588, 342, 106, 32);
            resetBtn.Click += (s, e) => OnResetDefault();
            Controls.Add(resetBtn);

            Button saveBtn = MakeButton("Save && Use", 480, 392, 116, 36);
            saveBtn.BackColor = Color.FromArgb(37, 99, 235);
            saveBtn.ForeColor = Color.White;
            saveBtn.FlatStyle = FlatStyle.Flat;
            saveBtn.FlatAppearance.BorderSize = 0;
            saveBtn.Click += (s, e) => OnSaveAndClose();
            Controls.Add(saveBtn);

            Button cancelBtn = MakeButton("Cancel", 604, 392, 90, 36);
            cancelBtn.Click += (s, e) =>
            {
                DialogResult = DialogResult.Cancel;
                Close();
            };
            Controls.Add(cancelBtn);
        }

        private static Button MakeButton(string text, int x, int y, int w, int h)
        {
            Button btn = new Button { Text = text, UseVisualStyleBackColor = true };
            btn.SetBounds(x, y, w, h);
            return btn;
        }

        private void RefreshList(int selectIndex)
        {
            _list.BeginUpdate();
            _list.Items.Clear();

            for (int i = 0; i < _images.Count; i++)
            {
                StoredImage img = _images[i];
                string item = (i + 1).ToString("00") + ". " + img.Name + "  (" + img.Width + " × " + img.Height + ")";
                _list.Items.Add(item);
            }

            _list.EndUpdate();

            if (_images.Count > 0)
            {
                int idx = Math.Max(0, Math.Min(selectIndex, _images.Count - 1));
                _list.SelectedIndex = idx;
            }

            UpdateSelectionUi();
        }

        private void UpdateSelectionUi()
        {
            int idx = _list.SelectedIndex;
            bool hasSelection = idx >= 0 && idx < _images.Count;

            _replaceBtn.Enabled = hasSelection;
            _removeBtn.Enabled = hasSelection;
            _upBtn.Enabled = hasSelection && idx > 0;
            _downBtn.Enabled = hasSelection && idx < _images.Count - 1;

            int count = _images.Count;
            _countLabel.Text = count + (count == 1 ? " image" : " images")
                + " · Match " + _matchPercent + "%\nSaved images auto-load on next launch.";

            if (_currentPreview != null)
            {
                _preview.Image = null;
                _currentPreview.Dispose();
                _currentPreview = null;
            }

            if (hasSelection)
            {
                StoredImage img = _images[idx];
                try
                {
                    _currentPreview = img.CreatePreviewBitmap();
                    _preview.Image = _currentPreview;
                }
                catch
                {
                }

                _details.Text = img.Name + "\nOriginal size: " + img.Width + " × " + img.Height + " px";
            }
            else
            {
                _details.Text = "Add an image to preview it here.";
            }
        }

        private void OnAddFiles()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "Select Target Images (Multi-select)";
                dlg.Filter = "Image Files (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp|All Files (*.*)|*.*";
                dlg.Multiselect = true;

                if (dlg.ShowDialog(this) != DialogResult.OK)
                    return;

                StringBuilder errors = new StringBuilder();
                int lastIndex = _list.SelectedIndex;

                for (int i = 0; i < dlg.FileNames.Length; i++)
                {
                    if (_images.Count >= ImageStore.MaxImages)
                    {
                        errors.AppendLine("A maximum of 64 images is supported.");
                        break;
                    }

                    string file = dlg.FileNames[i];
                    try
                    {
                        StoredImage img = StoredImage.FromFile(file);
                        _images.Add(img);
                        lastIndex = _images.Count - 1;
                    }
                    catch (Exception ex)
                    {
                        errors.AppendLine(Path.GetFileName(file) + ": " + ex.Message);
                    }
                }

                RefreshList(lastIndex);

                if (errors.Length > 0)
                {
                    MessageBox.Show(
                        this,
                        "Could not add image(s):\n" + errors.ToString(),
                        "Invalid Image",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }
            }
        }

        private void OnScreenSnip()
        {
            if (_images.Count >= ImageStore.MaxImages)
            {
                MessageBox.Show(
                    this,
                    "A maximum of 64 images is supported.",
                    "Notice",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            Form owner = Owner;
            Hide();
            if (owner != null)
                owner.Hide();

            Application.DoEvents();
            Thread.Sleep(220);

            try
            {
                using (ScreenSnipForm snip = new ScreenSnipForm())
                {
                    if (snip.ShowDialog() == DialogResult.OK && snip.CapturedCrop != null)
                    {
                        using (Bitmap crop = snip.CapturedCrop)
                        {
                            string name = "Snip_" + DateTime.Now.ToString("HHmmss") + ".png";
                            try
                            {
                                StoredImage img = StoredImage.FromBitmap(name, crop);
                                _images.Add(img);
                                RefreshList(_images.Count - 1);
                            }
                            catch (Exception ex)
                            {
                                MessageBox.Show(
                                    "Could not add image:\n" + ex.Message,
                                    "Invalid Image",
                                    MessageBoxButtons.OK,
                                    MessageBoxIcon.Warning);
                            }
                        }
                    }
                }
            }
            finally
            {
                if (owner != null)
                    owner.Show();
                Show();
                Activate();
            }
        }

        private void OnReplaceSelected()
        {
            int idx = _list.SelectedIndex;
            if (idx < 0 || idx >= _images.Count)
                return;

            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "Select Replacement Image";
                dlg.Filter = "Image Files (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp|All Files (*.*)|*.*";
                dlg.Multiselect = false;

                if (dlg.ShowDialog(this) != DialogResult.OK)
                    return;

                try
                {
                    StoredImage img = StoredImage.FromFile(dlg.FileName);
                    _images[idx] = img;
                    RefreshList(idx);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        this,
                        "Could not replace image:\n" + ex.Message,
                        "Invalid Image",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }
            }
        }

        private void OnRemoveSelected()
        {
            int idx = _list.SelectedIndex;
            if (idx < 0 || idx >= _images.Count)
                return;

            _images.RemoveAt(idx);
            RefreshList(Math.Min(idx, _images.Count - 1));
        }

        private void OnMove(int delta)
        {
            int idx = _list.SelectedIndex;
            int targetIdx = idx + delta;
            if (idx < 0 || targetIdx < 0 || targetIdx >= _images.Count)
                return;

            StoredImage temp = _images[idx];
            _images[idx] = _images[targetIdx];
            _images[targetIdx] = temp;
            RefreshList(targetIdx);
        }

        private void OnResetDefault()
        {
            try
            {
                List<StoredImage> defaults = _store.LoadDefaults();
                _images.Clear();
                _images.AddRange(defaults);
                RefreshList(0);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    this,
                    ex.Message,
                    "Reset Failed",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private void OnSaveAndClose()
        {
            try
            {
                _store.Save(_images);
                SavedImages = new List<StoredImage>(_images);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    this,
                    "Could not save images:\n" + ex.Message,
                    "Save Failed",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _currentPreview != null)
            {
                _currentPreview.Dispose();
                _currentPreview = null;
            }
            base.Dispose(disposing);
        }
    }

    sealed class MainForm : Form
    {
        private const int HotkeyId = 0x1001;
        private const int ColorTolerance = 32;

        private readonly ImageStore _imageStore = new ImageStore();
        private List<StoredImage> _storedImages = new List<StoredImage>();
        private List<Target> _targets = new List<Target>();

        private Label _status;
        private Button _startBtn;
        private Button _stopBtn;
        private Button _manageBtn;
        private ComboBox _matchCombo;
        private System.Windows.Forms.Timer _safetyTimer;
        private CancellationTokenSource _cts;

        private bool _running;
        private bool _closePending;
        private bool _hotkeyRegistered;
        private bool _f8WasDown;
        private int _matchPercent = 50;

        public MainForm()
        {
            Text = "Auto Medic · Custom Images";
            Font = new Font("Segoe UI", 9.5f);
            BackColor = Color.FromArgb(248, 250, 252);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(420, 230);

            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
            }

            BuildUi();
            Shown += (s, e) => OnFirstShown();
            FormClosing += OnMainFormClosing;
            FormClosed += OnMainFormClosed;
        }

        private void BuildUi()
        {
            Label titleLabel = new Label
            {
                Text = "Auto Medic",
                Font = new Font("Segoe UI", 15f, FontStyle.Bold),
                ForeColor = Color.FromArgb(15, 23, 42)
            };
            titleLabel.SetBounds(20, 16, 200, 30);
            Controls.Add(titleLabel);

            Label matchLabel = new Label
            {
                Text = "Match:",
                ForeColor = Color.DimGray,
                TextAlign = ContentAlignment.MiddleRight
            };
            matchLabel.SetBounds(264, 20, 58, 24);
            Controls.Add(matchLabel);

            _matchCombo = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _matchCombo.Items.AddRange(new object[] { "50%", "60%", "70%", "80%" });
            _matchCombo.SelectedIndex = 0;
            _matchCombo.SetBounds(326, 19, 74, 26);
            _matchCombo.SelectedIndexChanged += (s, e) =>
            {
                string selected = (_matchCombo.SelectedItem as string) ?? "50%";
                int pct;
                if (int.TryParse(selected.Replace("%", ""), out pct))
                {
                    _matchPercent = pct;
                    if (!_running)
                        SetReadyStatus();
                }
            };
            Controls.Add(_matchCombo);

            Label subtitleLabel = new Label
            {
                Text = "Cycles through images in order · Multi-image & screen snip",
                ForeColor = Color.DimGray,
                UseMnemonic = false
            };
            subtitleLabel.SetBounds(20, 50, 380, 20);
            Controls.Add(subtitleLabel);

            Panel statusPanel = new Panel
            {
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
            statusPanel.SetBounds(20, 78, 380, 44);
            Controls.Add(statusPanel);

            _status = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Color.FromArgb(30, 41, 59),
                UseMnemonic = false
            };
            statusPanel.Controls.Add(_status);

            _startBtn = new Button
            {
                Text = "Start",
                BackColor = Color.FromArgb(22, 163, 74),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold)
            };
            _startBtn.FlatAppearance.BorderSize = 0;
            _startBtn.SetBounds(20, 136, 116, 38);
            _startBtn.Click += (s, e) => StartRun();
            Controls.Add(_startBtn);

            _stopBtn = new Button
            {
                Text = "Stop",
                BackColor = Color.FromArgb(220, 38, 38),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                Enabled = false
            };
            _stopBtn.FlatAppearance.BorderSize = 0;
            _stopBtn.SetBounds(148, 136, 116, 38);
            _stopBtn.Click += (s, e) => RequestStop();
            Controls.Add(_stopBtn);

            _manageBtn = new Button
            {
                Text = "Manage Images",
                UseVisualStyleBackColor = true
            };
            _manageBtn.SetBounds(276, 136, 124, 38);
            _manageBtn.Click += (s, e) => OpenImageManager();
            Controls.Add(_manageBtn);

            Label footerLabel = new Label
            {
                Text = "Press F8 or move mouse to top-left corner to stop",
                ForeColor = Color.DimGray,
                TextAlign = ContentAlignment.MiddleCenter
            };
            footerLabel.SetBounds(20, 188, 380, 22);
            Controls.Add(footerLabel);

            _safetyTimer = new System.Windows.Forms.Timer { Interval = 50 };
            _safetyTimer.Tick += OnSafetyTick;
        }

        private void OnFirstShown()
        {
            _hotkeyRegistered = NativeWin32.RegisterHotKey(Handle, HotkeyId, NativeWin32.MOD_NONE, NativeWin32.VK_F8);
            LoadTargets();
            _safetyTimer.Start();
        }

        private void LoadTargets()
        {
            try
            {
                _storedImages = _imageStore.LoadOrDefault();
                RebuildTargetsFromStored();
                SetReadyStatus();
            }
            catch
            {
                _storedImages = new List<StoredImage>();
                _targets = new List<Target>();
                _status.Text = "Failed to load images. Click \"Manage Images\" to reconfigure.";
                _startBtn.Enabled = false;
            }
        }

        private void RebuildTargetsFromStored()
        {
            List<Target> targets = new List<Target>(_storedImages.Count);
            for (int i = 0; i < _storedImages.Count; i++)
                targets.Add(_storedImages[i].ToTarget());
            _targets = targets;
        }

        private void SetReadyStatus()
        {
            if (_targets.Count == 0)
            {
                _status.Text = "Click \"Manage Images\" to add images or reset defaults, then save.";
                _startBtn.Enabled = false;
                return;
            }

            int count = _targets.Count;
            _status.Text = "Ready · " + count + (count == 1 ? " image" : " images") + " · Match " + _matchPercent + "%";
            _startBtn.Enabled = true;
        }

        private void OpenImageManager()
        {
            if (_running)
                return;

            using (ImageManagerForm dlg = new ImageManagerForm(_imageStore, _storedImages, _matchPercent))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.SavedImages != null)
                {
                    _storedImages = dlg.SavedImages;
                    try
                    {
                        RebuildTargetsFromStored();
                        SetReadyStatus();
                    }
                    catch
                    {
                        _targets = new List<Target>();
                        _status.Text = "Failed to load images. Click \"Manage Images\" to reconfigure.";
                        _startBtn.Enabled = false;
                    }
                }
            }
        }

        private void StartRun()
        {
            if (_running)
                return;

            if (_targets.Count == 0)
            {
                _status.Text = "Click \"Manage Images\" to add images or reset defaults, then save.";
                return;
            }

            _running = true;
            _startBtn.Enabled = false;
            _stopBtn.Enabled = true;
            _manageBtn.Enabled = false;
            _matchCombo.Enabled = false;

            _cts = new CancellationTokenSource();
            CancellationToken token = _cts.Token;
            List<Target> runTargets = new List<Target>(_targets);
            double minRatio = _matchPercent / 100.0;

            Task.Factory.StartNew(
                () => RunLoop(runTargets, minRatio, token),
                token,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
        }

        private void RequestStop()
        {
            if (!_running)
                return;

            SetStatusThreadSafe("Stopping...");
            CancellationTokenSource cts = _cts;
            if (cts != null)
            {
                try { cts.Cancel(); } catch { }
            }
        }

        private void RunLoop(List<Target> targets, double minRatio, CancellationToken token)
        {
            int clickCount = 0;
            string finalStatus = "Stopped";
            Random rng = new Random();

            try
            {
                for (int sec = 3; sec >= 1; sec--)
                {
                    token.ThrowIfCancellationRequested();
                    SetStatusThreadSafe("Starting in " + sec + "s — switch to target window (F8 to stop)");
                    SleepInterruptible(1000, token);
                }

                RotationScanner scanner = new RotationScanner(targets);
                Rectangle screenBounds = Screen.PrimaryScreen.Bounds;

                while (!token.IsCancellationRequested)
                {
                    int idx;
                    Target target = scanner.NextTarget(out idx);
                    string progress = idx + "/" + scanner.Count;

                    Pixels screenPixels;
                    using (Bitmap screenBmp = new Bitmap(screenBounds.Width, screenBounds.Height, PixelFormat.Format24bppRgb))
                    {
                        using (Graphics g = Graphics.FromImage(screenBmp))
                        {
                            g.CopyFromScreen(screenBounds.Location, Point.Empty, screenBounds.Size);
                        }
                        screenPixels = Pixels.FromBitmap(screenBmp);
                    }

                    token.ThrowIfCancellationRequested();

                    Point center;
                    double bestRatio;
                    if (Matcher.TryFind(screenPixels, target, minRatio, ColorTolerance, token, out center, out bestRatio))
                    {
                        int clickX = screenBounds.X + center.X;
                        int clickY = screenBounds.Y + center.Y;
                        if (!NativeWin32.ClickAt(clickX, clickY, rng))
                            throw new InvalidOperationException("Unable to move the mouse cursor.");

                        clickCount++;
                        SetStatusThreadSafe("Scanning " + progress + " · Clicked " + clickCount + " · F8 to stop");
                        SleepInterruptible(650, token);
                    }
                    else
                    {
                        SetStatusThreadSafe("Scanning " + progress + " · Not found, skipping · F8 to stop");
                        SleepInterruptible(350, token);
                    }
                }

                finalStatus = "Stopped · " + clickCount + (clickCount == 1 ? " click" : " clicks") + " this session";
            }
            catch (OperationCanceledException)
            {
                finalStatus = "Stopped · " + clickCount + (clickCount == 1 ? " click" : " clicks") + " this session";
            }
            catch
            {
                finalStatus = "Runtime error, stopped";
            }

            FinishRunOnUi(finalStatus);
        }

        private static void SleepInterruptible(int totalMs, CancellationToken token)
        {
            int elapsed = 0;
            while (elapsed < totalMs)
            {
                token.ThrowIfCancellationRequested();
                int step = Math.Min(40, totalMs - elapsed);
                Thread.Sleep(step);
                elapsed += step;
            }
        }

        private void SetStatusThreadSafe(string text)
        {
            if (IsDisposed)
                return;

            try
            {
                if (InvokeRequired)
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (!IsDisposed)
                            _status.Text = text;
                    }));
                }
                else
                {
                    _status.Text = text;
                }
            }
            catch
            {
            }
        }

        private void FinishRunOnUi(string finalStatus)
        {
            if (IsDisposed)
                return;

            try
            {
                BeginInvoke((Action)(() =>
                {
                    if (IsDisposed)
                        return;

                    _running = false;
                    if (_cts != null)
                    {
                        _cts.Dispose();
                        _cts = null;
                    }

                    _startBtn.Enabled = _targets.Count > 0;
                    _stopBtn.Enabled = false;
                    _manageBtn.Enabled = true;
                    _matchCombo.Enabled = true;
                    _status.Text = finalStatus;

                    if (_closePending)
                        Close();
                }));
            }
            catch
            {
            }
        }

        private void OnSafetyTick(object sender, EventArgs e)
        {
            if (!_running)
            {
                _f8WasDown = NativeWin32.IsKeyDown((int)NativeWin32.VK_F8);
                return;
            }

            NativeWin32.POINT pt;
            if (NativeWin32.GetCursorPos(out pt))
            {
                Rectangle bounds = Screen.PrimaryScreen.Bounds;
                if (pt.X <= bounds.Left + 2 && pt.Y <= bounds.Top + 2)
                {
                    RequestStop();
                    return;
                }
            }

            bool f8Down = NativeWin32.IsKeyDown((int)NativeWin32.VK_F8);
            if (f8Down && !_f8WasDown)
                RequestStop();
            _f8WasDown = f8Down;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeWin32.WM_HOTKEY && m.WParam.ToInt32() == HotkeyId && _running)
                RequestStop();
            base.WndProc(ref m);
        }

        private void OnMainFormClosing(object sender, FormClosingEventArgs e)
        {
            if (_running)
            {
                e.Cancel = true;
                _closePending = true;
                RequestStop();
            }
        }

        private void OnMainFormClosed(object sender, FormClosedEventArgs e)
        {
            if (_safetyTimer != null)
            {
                _safetyTimer.Stop();
                _safetyTimer.Dispose();
            }

            if (_hotkeyRegistered)
            {
                NativeWin32.UnregisterHotKey(Handle, HotkeyId);
                _hotkeyRegistered = false;
            }
        }
    }
}
