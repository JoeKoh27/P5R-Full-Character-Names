using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using CriFs.V2.Hook.Interfaces;
using Reloaded.Mod.Interfaces;
using Reloaded.Mod.Interfaces.Internal;

namespace FullNames.Dynamic
{
    public sealed class Mod : IMod
    {
        internal const string ModId = "p5r.joe.fullnames";
        private ILoggerV1 logger;
        private SpeakerPatcher patcher;
        public Action Disposing { get; private set; }
        public void Start(IModLoaderV1 api) => Initialize(api);
        public void StartEx(IModLoaderV1 api, IModConfigV1 config) => Initialize(api);
        private void Initialize(IModLoaderV1 api)
        {
            var loader = (IModLoader)api; logger = loader.GetLogger();
            if (!loader.GetController<ICriFsRedirectorApi>().TryGetTarget(out var hook))
            {
                Log("CRI Hook API unavailable; local baseline files will be used."); return;
            }
            var directory = loader.GetDirectoryForModId(ModId);
            GameBaseline baseline = null;
            try { patcher = new SpeakerPatcher(Path.Combine(directory, "name_map.json"), Path.Combine(directory, "context_map.json")); }
            catch (Exception e) { Log("Cannot read name maps; preserving other mods' scripts. " + e.Message); }
            try { baseline = new GameBaseline(Path.Combine(directory, "baseline_paths.json"), hook.GetCriFsLib(), hook.GetCpkFilesInGameDir()); }
            catch (Exception e) { Log("Cannot initialise local game extraction: " + e.Message); }
            hook.AddBindCallback(context => Bind(context, patcher, Log, baseline));
        }
        internal static bool IsOwn(ICriFsRedirectorApi.BindFileInfo file) => string.Equals(file.ModId, ModId, StringComparison.OrdinalIgnoreCase);
        internal static string BindPath(string root, string route)
        {
            string output = Path.GetFullPath(Path.Combine(root, route));
            if (!output.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Unsafe bind path");
            return output;
        }
        internal static void WritePatchedFile(string output, byte[] changed)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            string temp = output + ".fullnames-" + Guid.NewGuid().ToString("N") + ".tmp";
            try { File.WriteAllBytes(temp, changed); File.Move(temp, output, true); }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        public static void Bind(ICriFsRedirectorApi.BindContext context, SpeakerPatcher patcher, Action<string> log, GameBaseline baseline = null)
        {
            int standalone = 0, patched = 0, unchanged = 0, failed = 0;
            string root = Path.GetFullPath(context.BindDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            foreach (var item in context.RelativePathToFileMap)
            {
                var files = item.Value;
                if (files.Count == 0) continue;
                string key = item.Key.Replace('/', Path.DirectorySeparatorChar);
                int split = key.IndexOf(Path.DirectorySeparatorChar);
                if (split < 0) continue;
                string relative = key.Substring(split + 1);
                if (!SpeakerPatcher.IsCandidate(relative)) continue;
                int external = files.FindLastIndex(f => !IsOwn(f));
                string output;
                try
                {
                    output = BindPath(root, key);
                }
                catch (Exception e) { failed++; log("Skipped unsafe route: " + relative + " (" + e.Message + ")"); continue; }
                bool generated = File.Exists(output);
                if (external < 0 && !generated) { standalone++; continue; }
                // Keep the normal winner among all other mods, irrespective of where
                // Full Names appears in Reloaded's priority list.
                if (external >= 0) files.Add(files[external]);
                if (patcher == null) { failed++; continue; }
                var source = generated ? output : files[external].FullPath;
                try
                {
                    if (new FileInfo(source).Length > 128L * 1024 * 1024) { unchanged++; continue; }
                    byte[] original = File.ReadAllBytes(source), changed = patcher.Patch(relative, original);
                    if (ReferenceEquals(original, changed)) { unchanged++; continue; }
                    WritePatchedFile(output, changed);
                    // CRI Hook also enumerates the generated bind directory after all
                    // callbacks. Publish the route now for any subsequent callbacks.
                    files.Add(new ICriFsRedirectorApi.BindFileInfo { ModId = ModId, FullPath = output, LastWriteTime = File.GetLastWriteTime(output) });
                    patched++;
                }
                catch (Exception e) { failed++; log("Preserved source for " + relative + ": " + e.Message); }
            }
            log($"Dynamic bind: {standalone} local baseline files, {patched} dynamically patched files, {unchanged} unchanged external files, {failed} failed validations (original sources preserved).");
            if (baseline != null && patcher != null)
            {
                try { baseline.Generate(context, patcher, log); }
                catch (Exception e) { log("Local generation interrupted; original game files preserved. " + e.Message); }
            }
        }
        private void Log(string text) => logger.PrintMessage("[Full Character Names] " + text, Color.LightGreen);
        public bool CanUnload() => false;
        public bool CanSuspend() => false;
        public void Suspend() { }
        public void Resume() { }
        public void Unload() { }
    }
}
