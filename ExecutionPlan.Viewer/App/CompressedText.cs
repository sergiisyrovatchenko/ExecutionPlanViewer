using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace ExecutionPlan.Viewer
{
    // A plan's source kept gzip-compressed (about 7 times smaller): made from text or a file, read back as a stream or one string
    internal static class CompressedText
    {
        // Text (clipboard, drag&drop, server) as gzip-compressed UTF-8
        public static byte[] Compress(string text)
        {
            using (var ms = new MemoryStream(Math.Max(1024, (text?.Length ?? 0) / 8)))
            {
                using (var gz = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
                using (var w = new StreamWriter(gz, new UTF8Encoding(false), 1 << 16)) w.Write(text ?? "");
                return ms.ToArray();
            }
        }

        // File compressed byte for byte (encoding and BOM kept) in small blocks: the whole file is never in memory
        public static byte[] CompressFile(string path)
        {
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16))
            using (var ms = new MemoryStream(Math.Max(1024, (int)Math.Min(int.MaxValue / 2, file.Length / 8))))
            {
                using (var gz = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
                    file.CopyTo(gz, 1 << 16);
                return ms.ToArray();
            }
        }

        // Source as a text stream, inflated while it is read; a BOM (UTF-16 files saved by SSMS) selects the encoding, else UTF-8
        public static StreamReader OpenText(byte[] data) =>
            new StreamReader(new GZipStream(new MemoryStream(data), CompressionMode.Decompress),
                new UTF8Encoding(false), true, 1 << 16);

        // The source back as one string
        public static string Decompress(byte[] data)
        {
            using (var r = OpenText(data)) return r.ReadToEnd();
        }
    }
}
