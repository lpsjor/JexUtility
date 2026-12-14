using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Jex.Utility.Logging;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Jex.Utility.Save
{
    public static class JexSaveManager
    {
        internal const string LogTag = "JexSave";
        private static readonly char[] InvalidSlotChars = { '<', '>', ':', '"', '/', '\\', '|', '?', '*' };
        private static readonly SemaphoreSlim IoLock = new(1, 1);

        private static string _rootDirectory;

        public static string RootDirectory =>
            string.IsNullOrEmpty(_rootDirectory)
                ? Path.Combine(Application.persistentDataPath, "JexSaves")
                : _rootDirectory;

        internal static JsonSerializerSettings UserJsonSettings { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnDomainReload()
        {
            _rootDirectory = null;
            UserJsonSettings = null;
        }

        public static void Configure(string rootDirectory = null, JsonSerializerSettings jsonSettings = null)
        {
            _rootDirectory = string.IsNullOrEmpty(rootDirectory) ? null : rootDirectory;
            UserJsonSettings = jsonSettings;
        }

        internal static void ResetForTesting()
        {
            ResetOnDomainReload();
        }

        public static async Task<bool> SaveAsync<T>(
            string slotId,
            T data,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsValidSlotId(slotId)) return false;

            if (IsUnityObject(data))
            {
                JexLog.Error(LogTag, $"Cannot save UnityEngine.Object for type '{typeof(T).Name}'.");
                return false;
            }

            if (data == null)
            {
                JexLog.Error(LogTag, $"Cannot save null data for type '{typeof(T).Name}'.");
                return false;
            }

            string raw;
            try
            {
                raw = JexUnityJsonConverters.Serialize(data, UserJsonSettings);
            }
            catch (Exception ex)
            {
                JexLog.Exception(ex);
                return false;
            }

            var rootDir = RootDirectory;
            var (ok, ioError) = await RunLockedIoAsync(
                () => WriteAtomic(rootDir, slotId, raw, true),
                cancellationToken);

            if (ioError != null) JexLog.Exception(ioError);
            return ok;
        }

        public static async Task<(bool Success, T Data)> LoadAsync<T>(
            string slotId,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsValidSlotId(slotId)) return (false, default);

            if (IsUnityObjectType<T>())
            {
                JexLog.Error(LogTag, $"Cannot load UnityEngine.Object type '{typeof(T).Name}'.");
                return (false, default);
            }

            var rootDir = RootDirectory;
            var settings = UserJsonSettings;
            var (success, data, warnings, healError) = await RunLockedIoAsync(
                () => LoadSlotLocked<T>(rootDir, slotId, settings),
                cancellationToken);

            if (warnings != null)
                for (var i = 0; i < warnings.Count; i++)
                    JexLog.Warning(LogTag, warnings[i]);

            if (healError != null) JexLog.Exception(healError);
            return (success, data);
        }

        public static bool Exists(string slotId)
        {
            if (!IsValidSlotId(slotId)) return false;

            var rootDir = RootDirectory;
            IoLock.Wait();
            try
            {
                return File.Exists(MainPath(rootDir, slotId)) || File.Exists(BackupPath(rootDir, slotId));
            }
            catch (Exception ex)
            {
                JexLog.Warning(LogTag, $"Exists check failed for '{slotId}': {ex.Message}");
                return false;
            }
            finally
            {
                IoLock.Release();
            }
        }

        public static bool Delete(string slotId)
        {
            if (!IsValidSlotId(slotId)) return false;

            var rootDir = RootDirectory;
            IoLock.Wait();
            try
            {
                var ok = true;
                ok &= TryDelete(MainPath(rootDir, slotId));
                ok &= TryDelete(BackupPath(rootDir, slotId));
                ok &= TryDelete(TempPath(rootDir, slotId));
                return ok;
            }
            finally
            {
                IoLock.Release();
            }
        }

        internal static bool IsUnityObjectType<T>()
        {
            return typeof(Object).IsAssignableFrom(typeof(T));
        }

        internal static bool IsUnityObject<T>(T value)
        {
            return IsUnityObjectType<T>() || value is Object;
        }

        internal static bool IsValidSlotId(string slotId)
        {
            if (string.IsNullOrWhiteSpace(slotId) ||
                slotId.Trim() != slotId ||
                slotId == "." ||
                slotId == ".." ||
                slotId.IndexOfAny(InvalidSlotChars) >= 0 ||
                HasControlChar(slotId) ||
                Path.GetFileName(slotId) != slotId)
            {
                JexLog.Error(LogTag, $"Invalid slotId '{slotId}'.");
                return false;
            }

            return true;
        }

        private static bool HasControlChar(string value)
        {
            for (var i = 0; i < value.Length; i++)
                if (value[i] <= 0x1F)
                    return true;

            return false;
        }

        private static bool TryDeserialize<T>(
            string slotId,
            string source,
            string raw,
            JsonSerializerSettings settings,
            ref List<string> warnings,
            out T data)
        {
            data = default;
            if (string.IsNullOrEmpty(raw)) return false;

            try
            {
                var result = JexUnityJsonConverters.Deserialize<T>(raw, settings);
                if (result == null)
                {
                    AddWarning(ref warnings, $"Save {source} payload for '{slotId}' deserialized to null.");
                    return false;
                }

                data = result;
                return true;
            }
            catch (Exception ex)
            {
                AddWarning(ref warnings, $"Save {source} load failed for '{slotId}': {ex.Message}");
                return false;
            }
        }

        private static async Task<TResult> RunLockedIoAsync<TResult>(
            Func<TResult> work,
            CancellationToken cancellationToken)
        {
            var locked = false;
            try
            {
                await IoLock.WaitAsync(cancellationToken).ConfigureAwait(false);
                locked = true;
#if !UNITY_WEBGL || UNITY_EDITOR
                await Awaitable.BackgroundThreadAsync();
#endif
                cancellationToken.ThrowIfCancellationRequested();
                return work();
            }
            finally
            {
                if (locked) IoLock.Release();
#if !UNITY_WEBGL || UNITY_EDITOR
                await Awaitable.MainThreadAsync();
#endif
            }
        }

        private static (bool Success, T Data, List<string> Warnings, Exception HealError) LoadSlotLocked<T>(
            string rootDir,
            string slotId,
            JsonSerializerSettings settings)
        {
            List<string> warnings = null;

            var mainRaw = TryReadFile(MainPath(rootDir, slotId), ref warnings);
            if (TryDeserialize<T>(slotId, "local", mainRaw, settings, ref warnings, out var data))
                return (true, data, warnings, null);

            var backupRaw = TryReadFile(BackupPath(rootDir, slotId), ref warnings);
            if (!TryDeserialize(slotId, "backup", backupRaw, settings, ref warnings, out data))
                return (false, default, warnings, null);

            AddWarning(ref warnings, $"Recovered save slot '{slotId}' from backup.");
            var (_, healError) = WriteAtomic(rootDir, slotId, backupRaw, false);
            return (true, data, warnings, healError);
        }

        private static (bool Ok, Exception Error) WriteAtomic(
            string rootDir,
            string slotId,
            string content,
            bool createBackup)
        {
            var tempPath = TempPath(rootDir, slotId);
            var mainPath = MainPath(rootDir, slotId);
            var backupPath = createBackup ? BackupPath(rootDir, slotId) : null;

            try
            {
                Directory.CreateDirectory(rootDir);
                WriteFlushed(tempPath, content);

                if (File.Exists(mainPath))
                    try
                    {
                        File.Replace(tempPath, mainPath, backupPath, true);
                    }
                    catch (Exception ex) when (ex is PlatformNotSupportedException || ex is IOException)
                    {
                        if (createBackup) File.Copy(mainPath, backupPath, true);
                        File.Copy(tempPath, mainPath, true);
                        TryDeleteSilent(tempPath);
                    }
                else
                    File.Move(tempPath, mainPath);

                return (true, null);
            }
            catch (Exception ex)
            {
                TryDeleteSilent(tempPath);
                return (false, ex);
            }
        }

        private static void WriteFlushed(string path, string content)
        {
            using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
            var bytes = Encoding.UTF8.GetBytes(content ?? string.Empty);
            stream.Write(bytes, 0, bytes.Length);
            try
            {
                stream.Flush(true);
            }
            catch (PlatformNotSupportedException)
            {
            }
            catch (NotSupportedException)
            {
            }
        }

        private static string TryReadFile(string path, ref List<string> warnings)
        {
            try
            {
                return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
            }
            catch (Exception ex)
            {
                AddWarning(ref warnings, $"Failed to read file '{path}': {ex.Message}");
                return null;
            }
        }

        private static bool TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
                return true;
            }
            catch (Exception ex)
            {
                JexLog.Warning(LogTag, $"Failed to delete file '{path}': {ex.Message}");
                return false;
            }
        }

        private static void TryDeleteSilent(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception)
            {
            }
        }

        private static void AddWarning(ref List<string> warnings, string message)
        {
            warnings ??= new List<string>(2);
            warnings.Add(message);
        }

        private static string MainPath(string rootDir, string slotId)
        {
            return Path.Combine(rootDir, slotId + ".json");
        }

        private static string BackupPath(string rootDir, string slotId)
        {
            return Path.Combine(rootDir, slotId + ".json.bak");
        }

        private static string TempPath(string rootDir, string slotId)
        {
            return Path.Combine(rootDir, slotId + ".json.tmp");
        }
    }
}