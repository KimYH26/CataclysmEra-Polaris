using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace Polaris
{
    internal static class CampFiles
    {
        public static string LocalDirectory
        {
            get
            {
                string path = Environment.GetEnvironmentVariable("POLARIS_SAVE_DIRECTORY");
                return string.IsNullOrEmpty(path) ? Application.persistentDataPath : path;
            }
        }

        public static bool IsStorageError(Exception error) =>
            error is IOException || error is UnauthorizedAccessException ||
            error is InvalidDataException || error is OverflowException;

        public static FileStream Lock(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            return new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        }

        // The caller holds the per-file lock. Only replace the previous save after flushing the new one.
        public static void WriteLocked(string path, string value)
        {
            string pending = path + ".tmp";
            var bytes = Encoding.ASCII.GetBytes(value);
            using (var file = new FileStream(pending, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes, 0, bytes.Length);
                file.Flush(true);
            }
            if (File.Exists(path)) File.Replace(pending, path, null);
            else File.Move(pending, path);
        }
    }
}
