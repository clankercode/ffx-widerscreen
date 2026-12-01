// Pure maths behind wide 3D (step 3): the wide scene-target size, the camera aspect, the game's own pillarbox maths
// for the output copy (reused for the Iggy menu rectangle), and the debounce that keeps a map load's 3D-flag dip
// from re-fitting the screen. No Fahrenheit or game types.
//
// Facts (ff33 research/ffx/2026-12-02-widerscreen-step3.md, FFX.exe build 25501027):
// - PhyreScene_setCameraAspectRatio 0x0066cbe0, 3D branch: main camera +0x150 = f32(a * 3.0 * 0.25 * f64[0x00b43d68])
//   (3.0 = f64 0x00b2c5c8, 0.25 = f64 0x00b34f90, 16/9 widened from f32). Verified (disassembly 0x0066cbe3..0x0066cc34).
// - PostProcessManager_setNon16By9Viewport 0x00698750, window wider than its output aspect o (f32 0x00c34154):
//   r = f32(W / H); q = f32(o * (1 / r)); x = trunc(W * (1 - q) * 0.5) (ftol2_sse), w = trunc(q * W) (fistp with
//   the rounding control forced to chop, 0x006988bc), rect (x, 0, w, H); window exactly o: (0, 0, W, H).
//   The same rect goes to IggyMenuManager_setViewportRect 0x00a26bd0 as (x, 0, w, H, W, H). Verified (disassembly
//   0x006987aa..0x006988f2).
// - g_PhyreScene3D 0x00ccb9c0 drops to 0 on every map unload (PhyreScene_fieldMapUnload 0x0065d580) and returns to 1
//   when the next 3D map loads (fieldMapLoadAsync 0x0065d02a / fieldMapLoad 0x0065cd5f): a 3D -> 3D room change or
//   battle start shows a few frames of "pre-rendered". Verified (xrefs); the dip itself: wide1 run (aspect note 7.2).

using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

internal static class Wide3DMath {
    /// <summary>f32 16/9 as the game stores it (0x00c34154, 0x00b41cf0).</summary>
    public const float SIXTEEN_BY_NINE_F32 = 1.7777778f;

    /// <summary>The scene-target size when the policy is wide: the window (render.aspect = window) or the largest box
    ///     of the custom aspect inside it (render.aspect = custom).</summary>
    public static SizeI WideTarget(WsConfig cfg, SizeI window) {
        if (window.IsEmpty) { return SizeI.Zero; }
        return cfg.Aspect == AspectSetting.Custom ? Coordinates.FitAspect(window, cfg.CustomAspect).Size : window;
    }

    /// <summary>W / H the way the game computes a ratio: integer to float, divided in double precision, stored as
    ///     f32. The output copy compares exactly this value with its aspect slot.</summary>
    public static float Ratio(SizeI s) => s.IsEmpty ? 0f : (float)((double)s.W / s.H);

    /// <summary>The 3D camera aspect for the PS2 frustum aspect <paramref name="a"/> (4/3 for every real-time 3D
    ///     scene) and the target aspect: the stock formula with the target aspect in place of 16/9. Hor+: only the
    ///     aspect changes, the vertical field of view (+0x154) stays.</summary>
    public static float CameraAspect(float a, float target_aspect) => (float)((double)a * 3.0 * 0.25 * target_aspect);

    /// <summary>The output copy's rectangle for a window and an output aspect, with the game's own float maths
    ///     (setNon16By9Viewport, pillarbox branch). Only the "window as wide or wider" cases are needed here; a
    ///     narrower window returns the whole window (the caller never asks for it).</summary>
    public static RectI OutputRect(SizeI window, float output_aspect) {
        if (window.IsEmpty) { return RectI.Empty; }
        float r = Ratio(window);
        if (!(r > output_aspect)) { return new RectI(0, 0, window.W, window.H); }
        float q = (float)((double)output_aspect * (1.0 / r));
        int x = (int)((1.0 - q) * window.W * 0.5);
        int w = (int)((double)q * window.W);
        return new RectI(x, 0, w, window.H);
    }

    /// <summary>The stock 16:9 output rectangle (what the game passes to the Iggy menus without widerscreen).</summary>
    public static RectI StockOutputRect(SizeI window) => OutputRect(window, SIXTEEN_BY_NINE_F32);
}

/// <summary>Decides when a policy change is applied. The one change it delays is a switch to "pre-rendered room"
///     while no map is loaded: every map unload clears the 3D flag (PhyreScene_fieldMapUnload) before the next map
///     sets it again, so a 3D -> 3D room change or battle start would otherwise re-fit to 16:9 and back. That change
///     waits until a map is present again (the next map's clusters are registered) or <see cref="MaxHoldFrames"/>
///     game updates pass. Every other change (movie, sphere grid, loading screen, settings, window, a loaded 2D room,
///     a 3D map starting to load) applies at once, before the frame that shows it is drawn.</summary>
internal sealed class PolicyDebouncer(int max_hold_frames) {
    public int MaxHoldFrames { get; } = Math.Max(1, max_hold_frames);
    public PolicyDecision Applied { get; private set; } = new(PolicyKind.Pillarbox16x9, PolicyReason.Unknown);
    /// <summary>Game updates the current held change has waited so far (0 = nothing held).</summary>
    public int HeldFrames { get; private set; }

    /// <summary>Whether this desired decision is the transient "no map loaded" state of a map change.</summary>
    public static bool IsTransit(PolicyDecision desired, PolicyInputs inp) =>
        desired.Reason == PolicyReason.PreRenderedRoom && !inp.MapPresent;

    /// <summary>One game update. Returns true when the applied <see cref="PolicyDecision.Kind"/> changed (the caller
    ///     re-fits); a reason-only change updates <see cref="Applied"/> and returns false.</summary>
    public bool Step(PolicyDecision desired, PolicyInputs inp) {
        if (desired.Kind == Applied.Kind) {
            Applied = desired;
            HeldFrames = 0;
            return false;
        }
        if (IsTransit(desired, inp) && ++HeldFrames < MaxHoldFrames) { return false; }
        Applied = desired;
        HeldFrames = 0;
        return true;
    }
}
