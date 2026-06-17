using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace UnlockVirtualization.Services
{
    public static class IconExtractor
    {
        private static readonly string TempIconDir = Path.Combine(Path.GetTempPath(), "UnlockVirtualization_Icons");
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

        public static string? ExtractIconToFile(string executablePath)
        {
            if (string.IsNullOrEmpty(executablePath) || !File.Exists(executablePath))
                return null;

            string fileName = Path.GetFileNameWithoutExtension(executablePath) + "_" + executablePath.GetHashCode() + ".png";
            string tempPath = Path.Combine(TempIconDir, fileName);

            if (File.Exists(tempPath))
                return tempPath;

            try
            {
                if (!Directory.Exists(TempIconDir))
                    Directory.CreateDirectory(TempIconDir);

                using var cts = new CancellationTokenSource(Timeout);
                using var reg = cts.Token.Register(() => { });

                Icon? icon = Icon.ExtractAssociatedIcon(executablePath);
                if (icon == null) return null;

                using var bitmap = icon.ToBitmap();

                using var ms = new MemoryStream();
                bitmap.Save(ms, ImageFormat.Png);
                File.WriteAllBytes(tempPath, ms.ToArray());

                return tempPath;
            }
            catch
            {
                return null;
            }
        }

        public static Task<string?> ExtractIconToFileAsync(string executablePath)
        {
            return Task.Run(() => ExtractIconToFile(executablePath));
        }
    }
}
