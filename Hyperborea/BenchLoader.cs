// SPDX-License-Identifier: AGPL-3.0-or-later
// Derived from Penumbra (https://github.com/xivdev/Penumbra), Copyright (C) Ottermandias and contributors, AGPL-3.0:
//   - Penumbra/Interop/Hooks/ResourceLoading/ResourceService.cs, ResourceLoader.cs, FileReadService.cs (path replacement, loose-file loading)
//   - Penumbra/Interop/Hooks/ResourceLoading/RsfService.cs (RSF handling for loose .mdl/.tex/.scd)
//   - Penumbra.GameData/Signatures.cs (function signatures)
// See NOTICE.md.

using Dalamud.Hooking;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;

namespace Hyperborea;

/// <summary>
/// Makes the game load chosen files from disk instead of its sqpack (same technique as Penumbra).
/// GetResourceSync/Async: while a redirect table is set, swap matching game paths for an absolute disk path.
/// DoFileJob: for those disk paths, switch the read to the game's loose-file mode.
/// RSF hooks: since Dawntrail the game refuses loose .mdl/.tex/.scd files unless told they are "local"
/// (ported from Penumbra's RsfService); only our own files, identified by CRC64, are affected.
/// With no redirect table set, every call passes straight through.
/// </summary>
public static unsafe class BenchLoader
{
    // ResourceManager.GetResourceSync / GetResourceAsync (FFXIVClientStructs), FileThread.DoFileJob (FFXIVClientStructs) and ReadFile (Penumbra.GameData).
    const string SigGetResourceSync = "E8 ?? ?? ?? ?? 48 8B C8 8B C3 F0 0F C0 81";
    const string SigGetResourceAsync = "E8 ?? ?? ?? 00 48 8B D8 EB ?? F0 FF 83 ?? ?? 00 00";
    const string SigDoFileJob = "40 56 41 56 48 83 EC ?? 0F BE 02";
    const string SigReadFile = "48 89 5C 24 ?? 48 89 6C 24 ?? 48 89 74 24 ?? 57 41 54 41 55 41 56 41 57 48 81 EC ?? ?? ?? ?? 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 84 24 ?? ?? ?? ?? 48 63 42";

    delegate nint GetResourceSyncDelegate(nint resourceManager, nint category, nint type, uint* hash, byte* path, nint unknown, nint debugPtr, uint debugInt);
    delegate nint GetResourceAsyncDelegate(nint resourceManager, nint category, nint type, uint* hash, byte* path, nint unknown, byte isUnknown, nint debugPtr, uint debugInt);
    delegate byte FileJobDelegate(nint fileThread, byte* fileDescriptor, int priority, byte isSync);

    // RSF (Penumbra.GameData signatures)
    const string SigCheckFileState = "E8 ?? ?? ?? ?? 48 85 C0 74 ?? 4C 8B C8 44 0F B6 C5";
    const string SigLoadTexFileLocal = "48 89 5C 24 ?? 48 89 6C 24 ?? 48 89 74 24 ?? 48 89 7C 24 ?? 41 56 48 83 EC ?? 49 8B E8 44 88 4C 24";
    const string SigLoadMdlFileLocal = "48 89 5C 24 ?? 55 56 57 41 54 41 55 41 56 41 57 48 8D 6C 24 ?? 48 81 EC ?? ?? ?? ?? 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 45 ?? 48 8B 72 ?? 4C 8B EA";
    const string SigLoadMdlFileExtern = "E8 ?? ?? ?? ?? EB 02 B0 F1";
    const string SigLodConfig = "48 8B 05 ?? ?? ?? ?? B3";
    const string SigTexHandleOnLoad = "40 53 55 41 54 41 55 41 56 41 57 48 81 EC ?? ?? ?? ?? 48 8B D9";
    const string SigTexHandleUpdateCategory = "0F B7 41 ?? FF C8";
    const string SigRsfServiceAddress = "48 8B 05 ?? ?? ?? ?? 84 C9";
    const string SigSoundOnLoad = "40 56 57 41 54 48 81 EC ?? ?? ?? ?? 80 3A ?? 45 0F B6 E0 48 8B F2 48 8B F9 75 ?? 83 BA ?? ?? ?? ?? ?? 72 ?? 48 8B 01 FF 90 ?? ?? ?? ?? 3C";
    const string SigLoadScdFileLocal = "48 89 5C 24 ?? 48 89 74 24 ?? 57 48 83 EC 30 8B 79 ?? 48 8B DA 8B D7";

    delegate nint CheckFileStateDelegate(nint ptr, ulong crc64);
    delegate byte LoadMdlFileExternDelegate(nint handle, nint unk1, byte unk2, nint ptr);
    delegate byte LoadMdlFileLocalDelegate(nint handle, nint unk1, byte unk2);
    delegate byte HandleOnLoadDelegate(nint handle, nint descriptor, byte unk);
    delegate byte LoadTexFileLocalDelegate(nint handle, int lod, nint descriptor, byte unk);
    delegate void TexUpdateCategoryDelegate(nint handle);

    static Hook<CheckFileStateDelegate> checkFileStateHook;
    static Hook<LoadMdlFileExternDelegate> loadMdlFileExternHook;
    static Hook<HandleOnLoadDelegate> texOnLoadHook;
    static Hook<HandleOnLoadDelegate> soundOnLoadHook;
    static LoadMdlFileLocalDelegate loadMdlFileLocal;
    static LoadTexFileLocalDelegate loadTexFileLocal;
    static HandleOnLoadDelegate loadScdFileLocal;
    static TexUpdateCategoryDelegate texUpdateCategory;
    static nint lodConfig;
    static nint* rsfService;
    static readonly nint CustomFileFlag = new(0xDEADBEEF);
    const int TexSomeLodFlag = 0x104;
    /// <summary>CRC64 of our disk paths (lowercase, forward slashes) -> file extension.</summary>
    static readonly ConcurrentDictionary<ulong, string> customCrc = new();
    static readonly ThreadLocal<bool> texReturnData = new(() => false);
    static readonly ThreadLocal<bool> scdReturnData = new(() => false);

    static Hook<GetResourceSyncDelegate> getResourceSyncHook;
    static Hook<GetResourceAsyncDelegate> getResourceAsyncHook;
    static Hook<FileJobDelegate> doFileJobHook;
    static FileJobDelegate readFile;

    // FileDescriptor layout (FFXIVClientStructs)
    const int FdFileMode = 0x00, FdFileInterface = 0x30, FdResourceHandle = 0x50, FdPath = 0x70;
    const int RhFileName = 0x48; // std::string
    const int LoadUnpackedResource = 0;

    public static string Error { get; private set; }
    public static bool Ready => Error == null && getResourceSyncHook != null;

    /// <summary>game path -> (native UTF-8 disk path, hash). Null when inactive.</summary>
    static volatile ConcurrentDictionary<string, (nint Path, uint Hash)> redirects;
    static readonly ConcurrentDictionary<string, nint> nativePaths = new();

    /// <summary>
    /// Called for requests the table doesn't cover while active: returns a disk path if the file is missing from retail but
    /// present in the benchmark (files whose names we never resolved), or null. Results are cached.
    /// </summary>
    public static Func<string, string> OnMiss;
    static readonly ConcurrentDictionary<string, bool> missChecked = new();
    static string cachePrefix = "";
    static int redirectCount, diskReadCount, diskReadFailCount;
    public static string Stats => $"redirected {redirectCount}, disk reads {diskReadCount}, failed reads {diskReadFailCount}";

    public static void Init()
    {
        try
        {
            getResourceSyncHook = Svc.Hook.HookFromAddress<GetResourceSyncDelegate>(Svc.SigScanner.ScanText(SigGetResourceSync), GetResourceSyncDetour);
            getResourceAsyncHook = Svc.Hook.HookFromAddress<GetResourceAsyncDelegate>(Svc.SigScanner.ScanText(SigGetResourceAsync), GetResourceAsyncDetour);
            doFileJobHook = Svc.Hook.HookFromAddress<FileJobDelegate>(Svc.SigScanner.ScanText(SigDoFileJob), DoFileJobDetour);
            readFile = Marshal.GetDelegateForFunctionPointer<FileJobDelegate>(Svc.SigScanner.ScanText(SigReadFile));
            checkFileStateHook = Svc.Hook.HookFromAddress<CheckFileStateDelegate>(Svc.SigScanner.ScanText(SigCheckFileState), CheckFileStateDetour);
            loadMdlFileExternHook = Svc.Hook.HookFromAddress<LoadMdlFileExternDelegate>(Svc.SigScanner.ScanText(SigLoadMdlFileExtern), LoadMdlFileExternDetour);
            texOnLoadHook = Svc.Hook.HookFromAddress<HandleOnLoadDelegate>(Svc.SigScanner.ScanText(SigTexHandleOnLoad), TexOnLoadDetour);
            soundOnLoadHook = Svc.Hook.HookFromAddress<HandleOnLoadDelegate>(Svc.SigScanner.ScanText(SigSoundOnLoad), SoundOnLoadDetour);
            loadMdlFileLocal = Marshal.GetDelegateForFunctionPointer<LoadMdlFileLocalDelegate>(Svc.SigScanner.ScanText(SigLoadMdlFileLocal));
            loadTexFileLocal = Marshal.GetDelegateForFunctionPointer<LoadTexFileLocalDelegate>(Svc.SigScanner.ScanText(SigLoadTexFileLocal));
            loadScdFileLocal = Marshal.GetDelegateForFunctionPointer<HandleOnLoadDelegate>(Svc.SigScanner.ScanText(SigLoadScdFileLocal));
            texUpdateCategory = Marshal.GetDelegateForFunctionPointer<TexUpdateCategoryDelegate>(Svc.SigScanner.ScanText(SigTexHandleUpdateCategory));
            lodConfig = Svc.SigScanner.GetStaticAddressFromSig(SigLodConfig);
            rsfService = (nint*)Svc.SigScanner.GetStaticAddressFromSig(SigRsfServiceAddress);
            checkFileStateHook.Enable();
            loadMdlFileExternHook.Enable();
            texOnLoadHook.Enable();
            soundOnLoadHook.Enable();
            getResourceSyncHook.Enable();
            getResourceAsyncHook.Enable();
            doFileJobHook.Enable();
        }
        catch (Exception e)
        {
            Error = $"File loader hooks failed (game update?): {e.Message}";
            e.Log();
            Dispose();
        }
    }

    /// <summary>Starts redirecting. Keys are lowercase game paths, values absolute disk paths.</summary>
    public static void SetRedirects(Dictionary<string, string> map, string cacheDir)
    {
        var table = new ConcurrentDictionary<string, (nint, uint)>();
        foreach (var (game, diskIn) in map)
        {
            if (MakeEntry(diskIn, out var entry)) table[game] = entry;
        }
        missChecked.Clear();
        cachePrefix = cacheDir.Replace('/', '\\').TrimEnd('\\') + "\\";
        redirectCount = diskReadCount = diskReadFailCount = 0;
        redirects = table;
        PluginLog.Information($"[Bench] redirect table set: {table.Count} paths, cache {cachePrefix}");
    }

    static readonly List<nint> preloaded = [];

    /// <summary>
    /// Loads the given files synchronously from the main thread and keeps them referenced.
    /// Used for materials: a loose .mdl loads its materials synchronously on the file thread, which deadlocks
    /// when one of them is already queued on that thread. Preloaded materials are already there, so nothing waits.
    /// </summary>
    public static void Preload(IEnumerable<string> gamePaths)
    {
        var rm = (nint)FFXIVClientStructs.FFXIV.Client.System.Resource.ResourceManager.Instance();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        inPreload = true;
        var n = 0;
        foreach (var path in gamePaths)
        {
            var category = CategoryOf(path);
            var ext = Path.GetExtension(path).TrimStart('.');
            uint type = 0;
            foreach (var c in ext) type = (type << 8) | c; // e.g. "mtrl" -> 0x6D74726C
            var hash = Lumina.Misc.Crc32.Get(path);
            var bytes = Encoding.UTF8.GetBytes(path + "\0");
            fixed (byte* p = bytes)
            {
                var handle = GetResourceSyncDetour(rm, (nint)(&category), (nint)(&type), &hash, p, 0, 0, 0);
                if (handle != 0) { preloaded.Add(handle); n++; }
            }
        }
        inPreload = false;
        PluginLog.Information($"[Bench] preloaded {n} files in {sw.ElapsedMilliseconds} ms");
    }

    /// <summary>
    /// ResourceCategory as the game passes it: category in the low bits, sub-index (expansion) in the top byte,
    /// and the area number in the second byte, e.g. bg/ex6/01_vsl_v7/... -> 0x06010002 (seen in game logs). Penumbra's FindResource splits it the same way.
    /// </summary>
    static uint CategoryOf(string path)
    {
        var parts = path.Split('/');
        uint cat = parts[0] switch { "common" => 0, "bgcommon" => 1, "bg" => 2, "cut" => 3, "chara" => 4, "shader" => 5, "ui" => 6, "sound" => 7, "vfx" => 8, "music" => 12, _ => 0 };
        uint idx = 0;
        if (parts.Length > 1 && parts[1].StartsWith("ex") && uint.TryParse(parts[1][2..], out var ex)) idx = ex;
        // bg/ex6/01_vsl_v7/... -> area number in the second byte (game passes 0x06010002 for it)
        uint area = 0;
        if (cat == 2 && parts.Length > 2 && parts[2].Length > 2 && parts[2][2] == '_' && uint.TryParse(parts[2][..2], out var a)) area = a;
        return (idx << 24) | (area << 16) | cat;
    }

    static readonly ConcurrentDictionary<string, bool> loggedCategories = new();

    static void ReleasePreloaded()
    {
        foreach (var h in preloaded)
        {
            try { ((FFXIVClientStructs.FFXIV.Client.System.Resource.Handle.ResourceHandle*)h)->DecRef(); }
            catch (Exception e) { e.Log(); }
        }
        preloaded.Clear();
    }

    public static void ClearRedirects()
    {
        ReleasePreloaded();
        redirects = null;
        PluginLog.Information($"[Bench] redirects cleared ({Stats})");
    }

    static bool MakeEntry(string diskIn, out (nint, uint) entry)
    {
        entry = default;
        // Forward slashes, like Penumbra: the game derives the RSF CRC64 from this string.
        var disk = diskIn.Replace('\\', '/');
        if (disk.Length >= 259) { PluginLog.Warning($"[Bench] path too long, skipped: {disk}"); return false; }
        var ptr = nativePaths.GetOrAdd(disk, d =>
        {
            var bytes = Encoding.UTF8.GetBytes(d);
            var p = Marshal.AllocHGlobal(bytes.Length + 1);
            Marshal.Copy(bytes, 0, p, bytes.Length);
            ((byte*)p)[bytes.Length] = 0;
            return p; // kept for the plugin's lifetime: in-flight loads may still point at it
        });
        var lower = disk.ToLowerInvariant();
        var ext = Path.GetExtension(lower);
        if (ext is ".mdl" or ".tex" or ".scd") customCrc[Crc64(lower)] = ext;
        entry = (ptr, Lumina.Misc.Crc32.Get(lower));
        return true;
    }

    static bool TryRedirect(byte* path, out (nint Path, uint Hash) target)
    {
        target = default;
        var table = redirects;
        if (table == null || path == null) return false;
        var s = Encoding.UTF8.GetString(MemoryMarshal.CreateReadOnlySpanFromNullTerminated(path));
        var key = s.ToLowerInvariant();
        if (!table.TryGetValue(key, out target))
        {
            // Not in the table: maybe a bench file we never had a name for (e.g. a hash collision with a retail file).
            if (OnMiss == null || key.Length == 0 || key[0] == '|' || key.Contains(':') || !missChecked.TryAdd(key, true)) return false;
            var disk = OnMiss(key);
            if (disk == null || !MakeEntry(disk, out var entry)) return false;
            table[key] = entry;
            target = entry;
            PluginLog.Information($"[Bench] served unlisted bench file: {key}");
        }
        var n = Interlocked.Increment(ref redirectCount);
        if (C.BenchVerboseLog || n <= 30) PluginLog.Information($"[Bench] redirect #{n}: {s}");
        return true;
    }

    /// <summary>Logs the category the game used vs. the one <see cref="CategoryOf"/> computes, once per folder/extension.</summary>
    [ThreadStatic] static bool inPreload;

    static void LogCategory(byte* path, nint category, nint type)
    {
        if (inPreload) return;
        var s = Encoding.UTF8.GetString(MemoryMarshal.CreateReadOnlySpanFromNullTerminated(path));
        var parts = s.Split('/');
        var key = (parts.Length > 1 ? parts[0] + "/" + parts[1] : parts[0]) + Path.GetExtension(s);
        if (!loggedCategories.TryAdd(key, true)) return;
        var actual = *(uint*)category;
        var computed = CategoryOf(s);
        PluginLog.Information($"[Bench] category {key}: game 0x{actual:X8}, computed 0x{computed:X8}{(actual == computed ? "" : "  MISMATCH")}, type 0x{*(uint*)type:X8}");
    }

    static nint GetResourceSyncDetour(nint rm, nint category, nint type, uint* hash, byte* path, nint unknown, nint debugPtr, uint debugInt)
    {
        try
        {
            if (TryRedirect(path, out var t))
            {
                LogCategory(path, category, type);
                *hash = t.Hash;
                path = (byte*)t.Path;
            }
        }
        catch (Exception e) { e.Log(); }
        return getResourceSyncHook.Original(rm, category, type, hash, path, unknown, debugPtr, debugInt);
    }

    static nint GetResourceAsyncDetour(nint rm, nint category, nint type, uint* hash, byte* path, nint unknown, byte isUnknown, nint debugPtr, uint debugInt)
    {
        try
        {
            if (TryRedirect(path, out var t))
            {
                LogCategory(path, category, type);
                *hash = t.Hash;
                path = (byte*)t.Path;
            }
        }
        catch (Exception e) { e.Log(); }
        return getResourceAsyncHook.Original(rm, category, type, hash, path, unknown, isUnknown, debugPtr, debugInt);
    }

    static byte DoFileJobDetour(nint fileThread, byte* fd, int priority, byte isSync)
    {
        try
        {
            if (nativePaths.Count > 0 && fd != null)
            {
                var rh = *(byte**)(fd + FdResourceHandle);
                var name = rh == null ? null : ReadStdString(rh + RhFileName);
                if (name != null && name.Replace('/', '\\').StartsWith(cachePrefix, StringComparison.OrdinalIgnoreCase))
                {
                    // Same as Penumbra's rooted-path load: read the file from disk instead of the sqpack.
                    *(int*)(fd + FdFileMode) = LoadUnpackedResource;
                    var buf = stackalloc char[0x11 + 0x0B + 14 + 260];
                    *(nint*)(fd + FdFileInterface) = (nint)((byte*)buf + 1);
                    var dst1 = (char*)(fd + FdPath);
                    var dst2 = buf + 0x11;
                    var n = Math.Min(name.Length, 259);
                    for (var i = 0; i < n; i++) { dst1[i] = name[i]; dst2[i] = name[i]; }
                    dst1[n] = '\0';
                    dst2[n] = '\0';
                    if (C.BenchVerboseLog) PluginLog.Information($"[Bench] disk read start sync={isSync} thread={Environment.CurrentManagedThreadId}: {name}");
                    var ret = readFile(fileThread, fd, priority, isSync);
                    var rn = Interlocked.Increment(ref diskReadCount);
                    if (ret == 0) Interlocked.Increment(ref diskReadFailCount);
                    if (C.BenchVerboseLog || rn <= 30 || ret == 0) PluginLog.Information($"[Bench] disk read #{rn} ret={ret} sync={isSync}: {name}");
                    return ret;
                }
            }
        }
        catch (Exception e) { e.Log(); }
        return doFileJobHook.Original(fileThread, fd, priority, isSync);
    }

    /// <summary>MSVC std::string: 16-byte inline buffer or pointer, size at +0x10, capacity at +0x18.</summary>
    static string ReadStdString(byte* s)
    {
        var size = *(ulong*)(s + 0x10);
        var cap = *(ulong*)(s + 0x18);
        if (size == 0 || size > 1024) return null;
        var data = cap >= 16 ? *(byte**)s : s;
        return Encoding.UTF8.GetString(data, (int)size);
    }

    /// <summary>FFXIV CRC64: CRC32 of the folder in the upper bytes, CRC32 of the file name in the lower bytes.</summary>
    static ulong Crc64(string lowerPath)
    {
        var slash = lowerPath.LastIndexOf('/');
        if (slash < 0) return Lumina.Misc.Crc32.Get(lowerPath);
        return ((ulong)Lumina.Misc.Crc32.Get(lowerPath[..slash]) << 32) | Lumina.Misc.Crc32.Get(lowerPath[(slash + 1)..]);
    }

    static nint CheckFileStateDetour(nint ptr, ulong crc64)
    {
        if (customCrc.TryGetValue(crc64, out var ext))
        {
            switch (ext)
            {
                case ".mdl": return CustomFileFlag;
                case ".tex": texReturnData.Value = true; return 0;
                case ".scd": scdReturnData.Value = true; return 0;
            }
        }
        return checkFileStateHook.Original(ptr, crc64);
    }

    static byte LoadMdlFileExternDetour(nint handle, nint unk1, byte unk2, nint ptr)
        => ptr == CustomFileFlag ? loadMdlFileLocal(handle, unk1, unk2) : loadMdlFileExternHook.Original(handle, unk1, unk2, ptr);

    static byte TexOnLoadDetour(nint handle, nint descriptor, byte unk)
    {
        var ret = texOnLoadHook.Original(handle, descriptor, unk);
        if (!texReturnData.Value) return ret;
        // The game rejected one of our textures: load it as a local file instead (Penumbra's approach).
        texReturnData.Value = false;
        var lod = 0;
        if ((*(byte*)(handle + TexSomeLodFlag) & 1) != 0 && *(byte*)lodConfig + 0xE == byte.MaxValue) lod = 2; // same expression as Penumbra
        ret = loadTexFileLocal(handle, lod, descriptor, unk);
        texUpdateCategory(handle);
        return ret;
    }

    static byte SoundOnLoadDetour(nint handle, nint descriptor, byte unk)
    {
        byte ret;
        if (*rsfService == 0)
        {
            *rsfService = 1;
            ret = soundOnLoadHook.Original(handle, descriptor, unk);
            *rsfService = 0;
        }
        else
        {
            ret = soundOnLoadHook.Original(handle, descriptor, unk);
        }
        if (!scdReturnData.Value) return ret;
        scdReturnData.Value = false;
        return loadScdFileLocal(handle, descriptor, unk);
    }

    public static void Dispose()
    {
        redirects = null;
        checkFileStateHook?.Dispose();
        loadMdlFileExternHook?.Dispose();
        texOnLoadHook?.Dispose();
        soundOnLoadHook?.Dispose();
        checkFileStateHook = null;
        loadMdlFileExternHook = null;
        texOnLoadHook = null;
        soundOnLoadHook = null;
        getResourceSyncHook?.Dispose();
        getResourceAsyncHook?.Dispose();
        doFileJobHook?.Dispose();
        getResourceSyncHook = null;
        getResourceAsyncHook = null;
        doFileJobHook = null;
    }
}
