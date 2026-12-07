// SPDX-License-Identifier: AGPL-3.0-or-later
// See NOTICE.md.

using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.Sound;

namespace Hyperborea;

/// <summary>
/// Benchmark weather sounds can leave a sound object without its backing data, and the game then crashes when the
/// weather sound changes (SoundManager.PlayWeatherSound) or the sound is updated. Both hooks only act in that state,
/// where the original code would dereference null, so normal gameplay is unaffected.
/// </summary>
public static unsafe class SoundGuard
{
    // Sound object update: when its type at +0xB0 is 2, it forwards to the object at +0xC8 without a null check.
    const string SigSoundObjectUpdate = "48 89 5C 24 18 57 48 83 EC 60 48 8B D9 8B FA 8B 89 B0 00 00 00 85 C9 0F 84";

    delegate void PlayWeatherSoundDelegate(SoundManager* manager, byte* path, uint fadeDuration);
    delegate void SoundObjectUpdateDelegate(nint obj, int arg);

    static Hook<PlayWeatherSoundDelegate> playWeatherSoundHook;
    static Hook<SoundObjectUpdateDelegate> soundObjectUpdateHook;

    public static void Init()
    {
        try
        {
            playWeatherSoundHook = Svc.Hook.HookFromAddress<PlayWeatherSoundDelegate>((nint)SoundManager.MemberFunctionPointers.PlayWeatherSound, PlayWeatherSoundDetour);
            soundObjectUpdateHook = Svc.Hook.HookFromAddress<SoundObjectUpdateDelegate>(Svc.SigScanner.ScanText(SigSoundObjectUpdate), SoundObjectUpdateDetour);
            playWeatherSoundHook.Enable();
            soundObjectUpdateHook.Enable();
        }
        catch (Exception e)
        {
            PluginLog.Warning($"[Bench] sound guard unavailable: {e.Message}");
        }
    }

    static void PlayWeatherSoundDetour(SoundManager* manager, byte* path, uint fadeDuration)
    {
        var current = manager->WeatherSoundData;
        if (current != null && path != null)
        {
            // The original reads the current sound's file name through this vfunc (+0x1B0) and crashes if it returns null.
            var getResource = (delegate* unmanaged<SoundData*, nint>)(*(nint**)current)[0x1B0 / 8];
            if (getResource(current) == 0)
            {
                PluginLog.Warning("[Bench] weather sound had no data; dropped it instead of crashing");
                manager->WeatherSoundData = null;
            }
        }
        playWeatherSoundHook.Original(manager, path, fadeDuration);
    }

    static void SoundObjectUpdateDetour(nint obj, int arg)
    {
        if (*(int*)(obj + 0xB0) == 2 && *(nint*)(obj + 0xC8) == 0) return;
        soundObjectUpdateHook.Original(obj, arg);
    }

    public static void Dispose()
    {
        playWeatherSoundHook?.Dispose();
        soundObjectUpdateHook?.Dispose();
        playWeatherSoundHook = null;
        soundObjectUpdateHook = null;
    }
}
