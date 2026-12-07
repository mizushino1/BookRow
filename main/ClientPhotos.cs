using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace main
{
    // Client photos live in a "ClientPhotos" folder next to the program (.exe), one file per client,
    // named after the client code (e.g. ClientPhotos\C0007.jpg). No database column is needed.
    public static class ClientPhotos
    {
        public const int MaxFileBytes = 5 * 1024 * 1024;
        private const int MaxSide = 600;

        public static string Folder
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ClientPhotos"); }
        }

        private static string PathFor(string clientCode)
        {
            string safe = new string((clientCode ?? "").Where(ch => char.IsLetterOrDigit(ch) || ch == '-' || ch == '_').ToArray());
            if (safe.Length == 0) throw new InvalidOperationException("Invalid client code for a photo.");
            return Path.Combine(Folder, safe + ".jpg");
        }

        public static bool Exists(string clientCode)
        {
            try { return File.Exists(PathFor(clientCode)); } catch { return false; }
        }

        // Reads a picked file into memory (so the file is not locked) and checks that it really is an image.
        public static Image ReadImage(string path)
        {
            var info = new FileInfo(path);
            if (!info.Exists) throw new InvalidOperationException("That file could not be found.");
            if (info.Length > MaxFileBytes) throw new InvalidOperationException("The photo is too large. Choose one under 5 MB.");
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var img = Image.FromStream(fs))
                    return new Bitmap(img);
            }
            catch (Exception)
            {
                throw new InvalidOperationException("That file is not a valid image. Use a JPG or PNG.");
            }
        }

        // Returns the saved photo (an in-memory copy) or null when the client has none. Caller disposes it.
        public static Image Load(string clientCode)
        {
            try
            {
                string p = PathFor(clientCode);
                if (!File.Exists(p)) return null;
                using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var img = Image.FromStream(fs))
                    return new Bitmap(img);
            }
            catch { return null; }
        }

        // Shrinks to at most 600 px on the long side and stores it as <clientCode>.jpg
        public static void Save(string clientCode, Image source)
        {
            string path = PathFor(clientCode);
            Directory.CreateDirectory(Folder);

            int w = source.Width, h = source.Height;
            double scale = Math.Min(1.0, (double)MaxSide / Math.Max(w, h));
            int nw = Math.Max(1, (int)(w * scale)), nh = Math.Max(1, (int)(h * scale));

            using (var bmp = new Bitmap(nw, nh))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.White);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(source, 0, 0, nw, nh);
                }
                var jpeg = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
                using (var ps = new EncoderParameters(1))
                {
                    ps.Param[0] = new EncoderParameter(Encoder.Quality, 90L);
                    bmp.Save(path, jpeg, ps);
                }
            }
        }

        public static void Delete(string clientCode)
        {
            try
            {
                string p = PathFor(clientCode);
                if (File.Exists(p)) File.Delete(p);
            }
            catch { }
        }
    }
}