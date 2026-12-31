using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LayoutFixer.Core;

public sealed class Settings
{
    public bool AutoFixEnabled { get; set; } = true;
    public bool MidWordFix { get; set; } = false;
    public ManualHotkey Hotkey { get; set; } = ManualHotkey.DoubleShift;
    public int DoubleShiftMaxGapMs { get; set; } = 300;
    public double AutoFixMargin { get; set; } = 0.5;

    /// Extra margin for corrected words of 4 letters or fewer (calibrated on held-out rare words).
    public double ShortWordExtraMargin { get; set; } = 1.5;

    /// Extra margin when an edge key is a letter on one layout and punctuation on the other.
    public double EdgeLetterExtraMargin { get; set; } = 0.0;

    /// Fewest keys typed before the mid-word check may fire.
    public int MidWordMinKeys { get; set; } = 4;

    /// Copies the detection settings onto <paramref name="detector"/>. This is the only place that maps settings
    /// to the detector; the app calls it at startup and after settings change.
    public void ConfigureDetector(Detector detector)
    {
        detector.Margin = AutoFixMargin;
        detector.ShortWordExtraMargin = ShortWordExtraMargin;
        detector.EdgeLetterExtraMargin = EdgeLetterExtraMargin;
        detector.MinPrefixKeys = MidWordMinKeys;
    }
    public bool StartWithWindows { get; set; } = false;

    /// 0 in files written before careful mode existed; see <see cref="Upgrade"/>.
    public int SettingsVersion { get; set; }

    /// Apps where auto-fix runs in careful mode.
    public List<string> CarefulProcesses { get; set; } = [.. CodeApps.Default];

    /// Older files listed terminals and editors as excluded. They now get careful mode instead. Runs once per file.
    public void Upgrade()
    {
        if (SettingsVersion >= 3) return;
        ExcludedProcesses.RemoveAll(name => CodeApps.Default.Contains(name, StringComparer.OrdinalIgnoreCase));
        SettingsVersion = 3;
    }

    /// Defaults apply to new settings files only; an existing file's list is the user's.
    public List<string> ExcludedProcesses { get; set; } =
    [
        "mstsc.exe", "KeePass.exe", "KeePassXC.exe", "1Password.exe", "Bitwarden.exe", "steam.exe",
    ];

    public LearnedWords Learned { get; set; } = new();

    /// Of the app's own text: "he", "en", or "" for the language of the computer.
    public string Language { get; set; } = "";

    /// Offer the other reading in a small bubble when it is not clear which one was meant.
    public bool ShowHints { get; set; } = true;

    /// Copies the fields the user owns (everything except Learned, AutoFixEnabled, MidWordFix and StartWithWindows,
    /// which the app changes from its menu and from typing) from <paramref name="edited"/>.
    public void CopyUserFieldsFrom(Settings edited)
    {
        Hotkey = edited.Hotkey;
        DoubleShiftMaxGapMs = edited.DoubleShiftMaxGapMs;
        AutoFixMargin = edited.AutoFixMargin;
        ShortWordExtraMargin = edited.ShortWordExtraMargin;
        EdgeLetterExtraMargin = edited.EdgeLetterExtraMargin;
        MidWordMinKeys = edited.MidWordMinKeys;
        ExcludedProcesses = edited.ExcludedProcesses;
        CarefulProcesses = edited.CarefulProcesses;
    }
}

public enum SaveResult
{
    Saved,
    SavedWithEdits,      // the file had been edited on disk: the user's fields were copied into the settings first
    SkippedInvalidEdit,  // the file was edited on disk but does not parse (yet): left alone
    SkippedUnreadable,   // the file could not be read right now: left alone
    SkippedLoadFailed,   // the file could not be read at startup: never overwritten in this session
}

/// Thread-safe. The file is hand-editable: comments and trailing commas are accepted, and edits made on disk while
/// the app runs are kept (see <see cref="Save"/>).
public sealed class SettingsStore
{
    private static readonly SettingsJson Json = new(new JsonSerializerOptions
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // keep Hebrew readable, not \uXXXX
        Converters = { new JsonStringEnumConverter<ManualHotkey>() },
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    });

    private readonly object _lock = new();
    private byte[]? _knownHash; // hash of the file as we last loaded or wrote it; null: no file then
    private bool _loadFailed;

    public SettingsStore(string path) => Path = path;

    public string Path { get; }

    /// The last <see cref="Load"/> found a corrupt file, kept aside as Path + ".bad", and returned defaults.
    public bool LastLoadCorrupt { get; private set; }

    public Settings Load()
    {
        lock (_lock)
        {
            LastLoadCorrupt = false;
            _loadFailed = false;
            byte[] bytes;
            try
            {
                if (!File.Exists(Path))
                {
                    _knownHash = null;
                    return new Settings();
                }
                bytes = File.ReadAllBytes(Path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _loadFailed = true; // defaults for now, but never written over the user's file
                return new Settings();
            }

            _knownHash = SHA256.HashData(bytes);
            if (Parse(bytes) is { } settings) return settings;
            LastLoadCorrupt = true;
            try { File.Copy(Path, Path + ".bad", overwrite: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // the original stays where it is; the next save replaces it with defaults only if it is unchanged
            }
            return new Settings();
        }
    }

    /// Writes <paramref name="settings"/>. If the file changed on disk since the last load or save, the user's edits
    /// win for every field the app does not own: they are copied into <paramref name="settings"/> first (the caller
    /// should then apply them) and the result is written. An edit that does not parse is left alone.
    public SaveResult Save(Settings settings)
    {
        lock (_lock)
        {
            if (_loadFailed) return SaveResult.SkippedLoadFailed;
            var result = SaveResult.Saved;
            byte[]? current;
            try
            {
                current = File.Exists(Path) ? File.ReadAllBytes(Path) : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return SaveResult.SkippedUnreadable;
            }
            if (current is not null && (_knownHash is null || !SHA256.HashData(current).AsSpan().SequenceEqual(_knownHash)))
            {
                if (Parse(current) is not { } edited) return SaveResult.SkippedInvalidEdit;
                settings.CopyUserFieldsFrom(edited);
                result = SaveResult.SavedWithEdits;
            }

            string json;
            lock (settings.Learned.SyncRoot) json = JsonSerializer.Serialize(settings, Json.Settings);
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            string temp = Path + ".tmp";
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, Path, overwrite: true);
            _knownHash = SHA256.HashData(bytes);
            return result;
        }
    }

    /// Null when the text is not valid settings: bad JSON, a null document or a null collection.
    private static Settings? Parse(byte[] bytes)
    {
        try
        {
            var settings = JsonSerializer.Deserialize(bytes, Json.Settings);
            return settings is { Learned: not null, ExcludedProcesses: not null, CarefulProcesses: not null } ? settings : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// Reading and writing settings without reflection, which the Mac library (NativeAOT) does not have.
[JsonSerializable(typeof(Settings))]
internal sealed partial class SettingsJson : JsonSerializerContext;
