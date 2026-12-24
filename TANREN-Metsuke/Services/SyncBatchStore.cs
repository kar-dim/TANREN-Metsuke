using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TANREN_Metsuke.Services;

// the hash tells us which files changed, the timestamp is just part of the protocol
public sealed record SyncFileMetadata(string Filename, long Modified, string Hash);
// Deleted = how many files will be removed, we don't touch the real files until the end
public sealed record SyncManifestResult(string SessionId, string[] Needed, int Deleted);

// the server calls this for one request at a time. Files wait in a temp folder until all of them are here
public sealed class SyncBatchStore(string folder) : IDisposable
{
    private Dictionary<string, string>? expected;
    private readonly HashSet<string> received = new(StringComparer.Ordinal);
    private int deleted;
    private string? sessionId;
    private bool committed;
    private readonly string transaction = WorkoutStorage.TransactionFolder(folder);
    private readonly string uploads = Path.Combine(WorkoutStorage.TransactionFolder(folder), "uploads");

    public SyncManifestResult Begin(IReadOnlyList<SyncFileMetadata> files)
    {
        // check the whole manifest first, a bad one shouldn't throw away a transfer we already have
        var manifest = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            if (file == null || !WorkoutJson.IsSyncableFilename(file.Filename) || file.Modified < 0 ||
                file.Hash == null || file.Hash.Length != 64 || !file.Hash.All(Uri.IsHexDigit) || !manifest.TryAdd(file.Filename, file.Hash.ToLowerInvariant()))
                throw new InvalidDataException("Invalid or duplicate manifest entry.");
        }
        lock (WorkoutStorage.Gate)
        {
            Abort();
            Directory.CreateDirectory(folder);
            Directory.CreateDirectory(uploads);
            expected = manifest;
            committed = false;
            sessionId = Guid.NewGuid().ToString("N");
            foreach (var (name, hash) in manifest)
            {
                var local = Path.Combine(folder, name);
                if (!File.Exists(local))
                    continue;
                var bytes = File.ReadAllBytes(local);
                if (ComputeHash(bytes) != hash)
                    continue;
                // same bytes, but the file can still be broken. Check it too
                WorkoutJson.Validate(name, Encoding.UTF8.GetString(bytes));
                received.Add(name);
            }
            deleted = Directory.EnumerateFiles(folder, "*.json")
                .Count(f => WorkoutJson.IsSyncableFilename(Path.GetFileName(f)) && !manifest.ContainsKey(Path.GetFileName(f)));
            var needed = manifest.Keys.Where(name => !received.Contains(name)).ToArray();
            return new SyncManifestResult(sessionId, needed, deleted);
        }
    }

    public void Upload(string id, string filename, JsonElement content)
    {
        if (!WorkoutJson.IsSyncableFilename(filename))
            throw new InvalidDataException("Invalid filename.");
        lock (WorkoutStorage.Gate)
        {
            CheckSession(id);
            if (committed || !expected!.TryGetValue(filename, out var hash))
                throw new InvalidOperationException("Send a manifest before uploading requested files.");
            if (content.ValueKind == JsonValueKind.Undefined)
                throw new InvalidDataException("Missing file content.");
            // hash exactly what the phone sent, even an extra space changes the hash
            var json = content.GetRawText();
            WorkoutJson.Validate(filename, json);
            var bytes = Encoding.UTF8.GetBytes(json);
            if (ComputeHash(bytes) != hash)
                throw new InvalidDataException("File content does not match the manifest hash. Restart sync with a fresh manifest.");
            // the phone sends the same file again if it didn't get our reply, that's fine
            if (received.Contains(filename))
                return;
            var destination = Path.Combine(uploads, filename);
            var temporary = destination + ".tmp";
            // write to a temp file first, rename it only if the write worked
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, destination, overwrite: true);
            received.Add(filename);
        }
    }

    public bool Complete(string id)
    {
        lock (WorkoutStorage.Gate)
        {
            CheckSession(id);
            // the phone can ask to complete twice, don't replace the data or reload again
            if (committed)
                return false;
            if (received.Count != expected!.Count)
                throw new InvalidOperationException("The transfer is incomplete. Upload every needed file before completing it.");
            // check all the files once more, something could have changed during the transfer
            foreach (var (name, hash) in expected)
            {
                var staged = Path.Combine(uploads, name);
                var path = File.Exists(staged) ? staged : Path.Combine(folder, name);
                if (!File.Exists(path) || ComputeHash(File.ReadAllBytes(path)) != hash)
                    throw new InvalidDataException("Files changed during sync. Send a fresh manifest.");
            }
            var changed = Commit();
            committed = true;
            return changed;
        }
    }

    private void CheckSession(string id)
    {
        if (expected == null || string.IsNullOrEmpty(id) || id != sessionId)
            throw new InvalidOperationException("Unknown or expired sync session. Send a fresh manifest.");
    }

    private bool Commit()
    {
        var changed = Directory.EnumerateFiles(uploads, "*.json").Any() || deleted > 0;
        if (!changed)
            return false;
        var next = Path.Combine(transaction, "next");
        if (Directory.Exists(next))
            Directory.Delete(next, recursive: true);
        // build the whole new folder first, and keep the files that sync doesn't care about
        CopyDirectory(folder, next);
        foreach (var path in Directory.EnumerateFiles(next, "*.json"))
            if (WorkoutJson.IsSyncableFilename(Path.GetFileName(path)) && !expected!.ContainsKey(Path.GetFileName(path)))
                File.Delete(path);
        foreach (var path in Directory.EnumerateFiles(uploads, "*.json"))
            File.Copy(path, Path.Combine(next, Path.GetFileName(path)), overwrite: true);

        // readers use the same lock. If we get cut off in the middle of the swap, Recover puts the old folder back
        var previous = Path.Combine(transaction, "previous");
        Directory.Move(folder, previous);
        try { Directory.Move(next, folder); }
        catch
        {
            Directory.Move(previous, folder);
            throw;
        }
        // keep the whole old folder as a backup. If this fails, Recover does it on the next load/start
        try { WorkoutStorage.ArchivePrevious(folder, previous); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return true;
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var item in new DirectoryInfo(source).EnumerateFileSystemInfos())
        {
            // don't follow links, they can point outside the workouts folder
            if (item.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("The workout directory cannot contain symbolic links.");
            var target = Path.Combine(destination, item.Name);
            if (item is DirectoryInfo)
                CopyDirectory(item.FullName, target);
            else
                File.Copy(item.FullName, target);
        }
    }

    private static string ComputeHash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private void Abort()
    {
        // if an old folder is still in there, save it first, then delete the temp files
        WorkoutStorage.Recover(folder);
        if (Directory.Exists(transaction))
            Directory.Delete(transaction, recursive: true);
        expected = null;
        received.Clear();
    }

    public void Dispose()
    {
        lock (WorkoutStorage.Gate)
            Abort();
    }
}
