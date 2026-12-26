using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using CriFs.V2.Hook.Interfaces;
using CriFsV2Lib.Definitions;

namespace FullNames.Dynamic
{
    // These are virtual CPK paths only. No original script data is distributed.
    // Read the user's EN/BASE archives via CRI Hook's existing extraction library.
    public sealed class GameBaseline
    {
        private const int MaxSize = 128 * 1024 * 1024;
        private readonly string[] routes;
        private readonly ICriFsLib library;
        private readonly string[] archives;
        public GameBaseline(string manifest, ICriFsLib library, IEnumerable<string> archives)
        {
            this.library = library;
            this.archives = new[] { "EN.CPK", "BASE.CPK" }.Select(name =>
            {
                var matches = archives.Where(p => string.Equals(Path.GetFileName(p), name, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (matches.Length != 1) throw new InvalidDataException("Expected one game archive named " + name);
                return matches[0];
            }).ToArray();
            routes = JsonSerializer.Deserialize<string[]>(File.ReadAllText(manifest)).Select(p => p.Replace('/', Path.DirectorySeparatorChar)).ToArray();
            if (routes.Length == 0 || routes.Distinct(StringComparer.OrdinalIgnoreCase).Count() != routes.Length || routes.Any(p => !SpeakerPatcher.IsCandidate(p) || Path.IsPathRooted(p) || p.Split(Path.DirectorySeparatorChar).Any(s => s.Length == 0 || s == "." || s == "..")))
                throw new InvalidDataException("Invalid baseline path manifest");
        }
        public void Generate(ICriFsRedirectorApi.BindContext context, SpeakerPatcher patcher, Action<string> log)
        {
            int generated = 0, external = 0, unchanged = 0, failed = 0;
            string root = Path.GetFullPath(context.BindDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            // CRI Hook normalises routes under R2, even when the input map is empty.
            var remaining = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string relative in routes)
            {
                string route = Path.Combine("R2", relative);
                string output = Mod.BindPath(root, route);
                if (context.RelativePathToFileMap.TryGetValue(route, out var files) && files.Any(f => !Mod.IsOwn(f)))
                {
                    // The dynamic pass already used the other mod's effective script.
                    external++; continue;
                }
                if (File.Exists(output))
                {
                    // A prior callback may have provided this route directly in the bind directory.
                    try
                    {
                        byte[] original = File.ReadAllBytes(output), patched = patcher.Patch(relative, original);
                        if (!ReferenceEquals(original, patched)) { Mod.WritePatchedFile(output, patched); generated++; }
                        else unchanged++;
                    }
                    catch (Exception e) { failed++; log("Preserved generated source for " + relative + ": " + e.Message); }
                    continue;
                }
                remaining.Add(relative, route);
            }
            foreach (string archivePath in archives)
            {
                if (remaining.Count == 0) break;
                using var stream = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = library.CreateCpkReader(stream, false);
                // Keep reads in CPK offset order to reduce seeks on mechanical drives.
                var files = reader.GetFiles().OrderBy(f => f.FileOffset);
                foreach (var file in files)
                {
                    string relative = string.IsNullOrEmpty(file.Directory) ? file.FileName : Path.Combine(file.Directory, file.FileName);
                    relative = relative.Replace('/', Path.DirectorySeparatorChar);
                    if (!remaining.Remove(relative, out string route)) continue;
                    try
                    {
                        if (file.ExtractSize < 1 || file.ExtractSize > MaxSize || file.FileSize < 1 || file.FileSize > MaxSize || !string.IsNullOrEmpty(file.UserString))
                            throw new InvalidDataException("Unsupported CPK entry size or encryption marker");
                        using var extracted = reader.ExtractFile(file);
                        if (extracted.Count != file.ExtractSize) throw new InvalidDataException("CPK extracted size mismatch");
                        var original = extracted.Span.ToArray(); var patched = patcher.Patch(relative, original);
                        if (ReferenceEquals(original, patched)) { unchanged++; continue; }
                        string output = Mod.BindPath(root, route);
                        Mod.WritePatchedFile(output, patched);
                        if (!context.RelativePathToFileMap.TryGetValue(route, out var entry)) context.RelativePathToFileMap.Add(route, entry = new());
                        entry.Add(new ICriFsRedirectorApi.BindFileInfo { ModId = Mod.ModId, FullPath = output, LastWriteTime = File.GetLastWriteTime(output) });
                        generated++;
                    }
                    catch (Exception e) { failed++; log("Preserved game source for " + relative + ": " + e.Message); }
                }
            }
            foreach (string missing in remaining.Keys) { failed++; log("Baseline path not found in the installed game: " + missing); }
            log($"Local game generation: {generated} patched CPK files, {external} routes supplied by other mods, {unchanged} unchanged files, {failed} failed validations (original sources preserved).");
        }
    }
}
