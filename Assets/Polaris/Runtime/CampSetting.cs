using System;
using System.IO;

namespace Polaris
{
    internal enum CampSaveState { Defaults, Saved, ReadFailed, WriteFailed }

    // Each preference has its own file so a failed write never replaces another setting.
    internal abstract class CampSetting<T> where T : struct
    {
        readonly string path;
        public T? Value { get; private set; }
        public CampSaveState State { get; private set; }

        protected CampSetting(string directory, string fileName)
        {
            path = Path.Combine(directory, fileName);
        }

        protected abstract T Parse(string value);
        protected abstract string Format(T value);

        protected void Load()
        {
            Value = null;
            State = CampSaveState.Defaults;
            try
            {
                string value = File.ReadAllText(path);
                if (value == "v1|default") return;
                Value = Parse(value);
                State = CampSaveState.Saved;
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (Exception error) when (CampFiles.IsStorageError(error))
            {
                // Only an explicit edit or reset should replace an unreadable file.
                State = CampSaveState.ReadFailed;
            }
        }

        public void Store(T? value)
        {
            // The selection remains usable in this session if storage is unavailable.
            Value = value;
            try
            {
                string text = value.HasValue ? Format(value.Value) : "v1|default";
                using (CampFiles.Lock(path)) CampFiles.WriteLocked(path, text);
                State = value.HasValue ? CampSaveState.Saved : CampSaveState.Defaults;
            }
            catch (Exception error) when (CampFiles.IsStorageError(error))
            {
                State = CampSaveState.WriteFailed;
            }
        }

        public void Retry()
        {
            if (State == CampSaveState.ReadFailed) Load();
            else if (State == CampSaveState.WriteFailed) Store(Value);
        }
    }

    internal sealed class CampTimeSave : CampSetting<ExpeditionTime>
    {
        public CampTimeSave(string directory) : base(directory, "expedition-time.txt") => Load();

        protected override ExpeditionTime Parse(string value) => value switch
        {
            "v1|day" => ExpeditionTime.Day,
            "v1|night" => ExpeditionTime.Night,
            _ => throw new InvalidDataException("Invalid expedition time.")
        };

        protected override string Format(ExpeditionTime value) => value switch
        {
            ExpeditionTime.Day => "v1|day",
            ExpeditionTime.Night => "v1|night",
            _ => throw new ArgumentOutOfRangeException(nameof(value))
        };
    }

    internal sealed class CampRoleSave : CampSetting<ExplorerRole>
    {
        public CampRoleSave(string directory) : base(directory, "selected-role.txt") => Load();

        protected override ExplorerRole Parse(string value) => value switch
        {
            "v1|fighter" => ExplorerRole.Fighter,
            "v1|mage" => ExplorerRole.Mage,
            _ => throw new InvalidDataException("Invalid camp role.")
        };

        protected override string Format(ExplorerRole value) => value switch
        {
            ExplorerRole.Fighter => "v1|fighter",
            ExplorerRole.Mage => "v1|mage",
            _ => throw new ArgumentOutOfRangeException(nameof(value))
        };
    }
}
