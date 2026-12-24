using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace TANREN_Metsuke.Services;

// backups and recovery of the workouts folder, with a lock so nobody reads it in the middle of a swap
public static class WorkoutStorage
{
    // every sync that changes something keeps a full copy of the old data, we only keep this many
    public const int MaxBackups = 20;
    private const string BackupTimestamp = "yyyyMMdd-HHmmss";

    // with this lock you see the old folder or the new one, never something half written
    public static object Gate { get; } = new();

    // keep the temp folder next to the real one, this way the move stays on the same drive
    internal static string TransactionFolder(string folder) =>
        Path.Combine(ParentOf(folder), "." + Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)) + "-sync");

    public static void Recover(string folder)
    {
        lock (Gate)
        {
            var previous = Path.Combine(TransactionFolder(folder), "previous");
            if (!Directory.Exists(previous))
                return;
            // no real folder means the swap stopped halfway, put the old one back. If not, keep the old one as a backup
            if (!Directory.Exists(folder))
                Directory.Move(previous, folder);
            else
                ArchivePrevious(folder, previous);
        }
    }

    internal static void ArchivePrevious(string folder, string previous)
    {
        var backups = Path.Combine(ParentOf(folder), "sync-backups");
        Directory.CreateDirectory(backups);
        // add a random part to the name, two syncs in the same second would clash without it
        var created = $"{DateTime.UtcNow.ToString(BackupTimestamp, CultureInfo.InvariantCulture)}-{Guid.NewGuid():N}";
        Directory.Move(previous, Path.Combine(backups, created));
        PruneBackups(backups, created);
    }

    // never delete the backup we just made, if the PC clock went back it can look like the oldest one
    private static void PruneBackups(string backups, string created)
    {
        try
        {
            var expired = Directory.EnumerateDirectories(backups)
                .Where(path => Path.GetFileName(path) != created && IsBackupName(Path.GetFileName(path)))
                .OrderByDescending(Path.GetFileName, StringComparer.Ordinal)
                .Skip(MaxBackups - 1)
                .ToList();
            foreach (var path in expired)
                Directory.Delete(path, recursive: true);
        }
        // the sync is already done here, if an old backup is locked we try again next time
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    // we only delete folders with the names we give, anything else the user put here stays
    private static bool IsBackupName(string name) =>
        name.Length == BackupTimestamp.Length + 33 && name[BackupTimestamp.Length] == '-' &&
        DateTime.TryParseExact(name[..BackupTimestamp.Length], BackupTimestamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out _) &&
        Guid.TryParseExact(name[(BackupTimestamp.Length + 1)..], "N", out _);

    private static string ParentOf(string folder) => Path.GetDirectoryName(Path.GetFullPath(Path.TrimEndingDirectorySeparator(folder)))!;
}
