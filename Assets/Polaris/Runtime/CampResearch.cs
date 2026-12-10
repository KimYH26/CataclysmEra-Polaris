using System;
using System.Globalization;
using System.IO;

namespace Polaris
{
    public sealed class CampResearch
    {
        readonly string path;

        readonly struct Progress
        {
            public readonly long Earned, Balance;
            public readonly int PackLevel;

            public Progress(long earned, long balance, int packLevel)
            {
                Earned = earned;
                Balance = balance;
                PackLevel = packLevel;
            }
        }

        Progress? saved;
        public long? Total => saved?.Earned;
        public long? Balance => saved?.Balance;
        public int PackLevel => saved?.PackLevel ?? 0;
        public bool SaveFailed { get; private set; }

        public static CampResearch OpenLocal() => new CampResearch(CampFiles.LocalDirectory);

        public CampResearch(string directory)
        {
            path = Path.Combine(directory, "camp-research.txt");
            Refresh();
        }

        public void Refresh()
        {
            try { saved = ReadProgress(); SaveFailed = false; }
            catch (Exception error) when (CampFiles.IsStorageError(error)) { SaveFailed = true; }
        }

        Progress ReadProgress()
        {
            string value;
            try { value = File.ReadAllText(path); }
            catch (FileNotFoundException) { return default; }
            catch (DirectoryNotFoundException) { return default; }
            // Older saves held only lifetime earnings. All of those points are still available.
            if (long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long total))
                return new Progress(total, total, 0);
            var fields = value.Split('|');
            if (fields.Length == 4 && fields[0] == "v2" &&
                long.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out total) &&
                long.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out long balance) &&
                int.TryParse(fields[3], NumberStyles.None, CultureInfo.InvariantCulture, out int level) && balance <= total)
                return new Progress(total, balance, level);
            throw new InvalidDataException("Invalid camp progress.");
        }

        public bool TryCredit(int points)
        {
            if (points <= 0) throw new ArgumentOutOfRangeException(nameof(points));
            return TryUpdate(current => new Progress(checked(current.Earned + points),
                checked(current.Balance + points), current.PackLevel));
        }

        public bool TryBuyPackSlot(int expectedLevel, int cost)
        {
            if (cost <= 0) throw new ArgumentOutOfRangeException(nameof(cost));
            return TryUpdate(current =>
            {
                if (current.PackLevel != expectedLevel || current.Balance < cost) return null;
                return new Progress(current.Earned, current.Balance - cost, checked(current.PackLevel + 1));
            });
        }

        bool TryUpdate(Func<Progress, Progress?> change)
        {
            try
            {
                // Check the offered tier and funds against the latest save, under the same lock as the write.
                using (CampFiles.Lock(path))
                {
                    saved = ReadProgress();
                    var next = change(saved.Value);
                    if (!next.HasValue)
                    {
                        SaveFailed = false;
                        return false;
                    }
                    var progress = next.Value;
                    CampFiles.WriteLocked(path, FormattableString.Invariant(
                        $"v2|{progress.Earned}|{progress.Balance}|{progress.PackLevel}"));
                    saved = progress;
                }
                SaveFailed = false;
                return true;
            }
            catch (Exception error) when (CampFiles.IsStorageError(error))
            {
                SaveFailed = true;
                return false;
            }
        }
    }
}
