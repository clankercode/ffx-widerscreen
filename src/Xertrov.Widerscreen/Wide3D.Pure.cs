// Pure maths behind wide 3D (step 3): the wide scene-target size, the camera aspect, the game's own pillarbox maths
// for the output copy (reused for the Iggy menu rectangle), and the debounce that keeps a map load's 3D-flag dip
// from re-fitting the screen. No Fahrenheit or game types.
//
// Facts (ff33 research/ffx/2026-12-02-widerscreen-step3.md, FFX.exe build 25501027):
// - PhyreScene_setCameraAspectRatio 0x0066cbe0, 3D branch: main camera +0x150 = f32(a * 3.0 * 0.25 * f64[0x00b43d68])
//   (3.0 = f64 0x00b2c5c8, 0.25 = f64 0x00b34f90, 16/9 widened from f32). Verified (disassembly 0x0066cbe3..0x0066cc34).
// - PostProcessManager_setNon16By9Viewport 0x00698750 passes its output rect to IggyMenuManager_setViewportRect
//   0x00a26bd0 as (x, y, w, h, W, H); the stock 16:9 rect is Coordinates.OutputViewport. Verified (disassembly
//   0x006987aa..0x006988f2).
// - g_PhyreScene3D 0x00ccb9c0 drops to 0 on every map unload (PhyreScene_fieldMapUnload 0x0065d580) and returns to 1
//   when the next 3D map loads (fieldMapLoadAsync 0x0065d02a / fieldMapLoad 0x0065cd5f): a 3D -> 3D room change or
//   battle start shows a few frames of "pre-rendered". Verified (xrefs); the dip itself: wide1 run (aspect note 7.2).

using Xertrov.Widerscreen.Api;

namespace Xertrov.Widerscreen;

internal static class Wide3DMath {
    public static bool Expands(PolicyKind kind) => kind is PolicyKind.Wide or PolicyKind.Tall;

    /// <summary>f32 16/9 as the game stores it (0x00c34154, 0x00b41cf0).</summary>
    public const float SIXTEEN_BY_NINE_F32 = 1.7777778f;

    /// <summary>The scene-target size when the policy expands 3D: the window (render.aspect = window) or the largest box
    ///     of the custom aspect inside it (render.aspect = custom). A custom aspect wider than the window gives the
    ///     window: the output copy can pillarbox a narrower target, but its letterbox branch ignores the slot (k = r x
    ///     0.5625, f64 0x00b47c90), so a wider target would be drawn stretched past the window's top and bottom.</summary>
    public static SizeI WideTarget(WsConfig cfg, SizeI window) {
        if (window.IsEmpty) { return SizeI.Zero; }
        if (cfg.Aspect != AspectSetting.Custom || cfg.CustomAspect >= (double)window.W / window.H) { return window; }
        return Coordinates.FitAspect(window, cfg.CustomAspect).Size;
    }

    /// <summary>W / H as the f32 the output copy compares with its aspect slot (f32(W) / f32(H), stored as f32, as
    ///     Coordinates.OutputViewport computes it). Writing exactly this value makes the copy fill the window.</summary>
    public static float Ratio(SizeI s) => s.IsEmpty ? 0f : (float)s.W / (float)s.H;

    /// <summary>The f32 in the output copy's aspect slot (0x00c34154) under a policy kind: the wide target's
    ///     <see cref="Ratio"/> when wide (h_set_resolution_scale writes it), the stock 16/9 otherwise.</summary>
    public static float SlotAspect(WsConfig cfg, SizeI window, PolicyKind kind) {
        if (!Expands(kind)) { return SIXTEEN_BY_NINE_F32; }
        SizeI t = WideTarget(cfg, window);
        return t.IsEmpty ? SIXTEEN_BY_NINE_F32 : Ratio(t);
    }

    /// <summary>The 3D camera aspect for the PS2 frustum aspect <paramref name="a"/> (4/3 for every real-time 3D
    ///     scene) and the target aspect: the stock formula with the target aspect in place of 16/9. Hor+: only the
    ///     aspect changes, the vertical field of view (+0x154) stays.</summary>
    public static float CameraAspect(float a, float target_aspect) => (float)((double)a * 3.0 * 0.25 * target_aspect);

    /// <summary>Vertical span in units of the stock 16:9 band. Wide and empty targets leave it unchanged.</summary>
    public static double TallScale(SizeI target) => target.IsEmpty ? 1.0 : Math.Max(1.0, (16.0 / 9) * target.H / target.W);

    /// <summary>Keep the horizontal tangent of half the FOV fixed using the reciprocal aspect change.</summary>
    public static float VerticalFov(float stock, double k) => k <= 1.0 || !(stock > 0) || stock >= Math.PI
        ? stock : (float)(2 * Math.Atan(k * Math.Tan(stock / 2.0)));
}

/// <summary>The stock (after level overrides) and rendered FOV of the last camera rebuild.</summary>
internal readonly record struct CameraFovSample(float Stock, float Rendered) {
    public float ForMagicSave(float live, bool sameCamera) => sameCamera && live == Rendered ? Stock : live;
}

/// <summary>Review M2: a re-fit while the applied kind stays wide. A live change of render.aspect (window to custom or back)
///     or of the custom aspect keeps the kind Wide, so <see cref="PolicyDebouncer.Step"/> does not re-fit; the scene
///     target, the output slot and the cameras would keep the old aspect.</summary>
internal static class WideRefit {
    /// <summary>Whether to re-fit now: the applied kind is wide and the target the settings and window ask for
    ///     (<paramref name="want"/> = <see cref="Wide3DMath.WideTarget"/>) differs from the scene target the game holds.
    ///     <paramref name="last_want"/> is the target the last re-fit asked for: one re-fit per wanted size, so a
    ///     re-fit that does not take (no scene yet, a hook bypassed) is not retried every update.</summary>
    public static bool Needed(PolicyKind applied, SizeI want, SizeI target, SizeI last_want) =>
        Wide3DMath.Expands(applied) && !want.IsEmpty && want != target && want != last_want;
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
