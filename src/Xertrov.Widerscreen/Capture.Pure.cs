// Review L5: the writer capture and the cursor-slot tags as pure state machines, so their rules are tested. The module
// (WiderscreenModule.Anchor.cs) feeds them the record header's vertex count and position array; no game types here.
//
// Facts (ff33 research/ffx/2026-12-02-widerscreen-step5.md): graphicDrawUIElement 0x0063eee0 and graphicFontDraw
// 0x00640660 call MenuManager_GetMenuVertexInfo 0x0067ba50 for the record their quad goes into and append 4 vertices
// (header +4 count, +0xc positions, float3 each). A writer can nest through RemapButtonIcon (a button glyph): the
// outer capture is saved and restored. TOBtlSetCurPos 0x008999f0 queues up to 4 hand cursors; TOBtlDrawCursors
// 0x008930f0 draws them in queue order through TOMakePktShapeCursor 0x008feb00.

namespace Xertrov.Widerscreen;

/// <summary>One writer call's capture: the record header (opaque handle) and its vertex count when the writer took it.</summary>
internal readonly record struct WriterCapture(bool Armed, nint Header, int Before) {
    public static readonly WriterCapture None = new(false, 0, 0);
    public static readonly WriterCapture ArmedEmpty = new(true, 0, 0);

    /// <summary>GetMenuVertexInfo returned <paramref name="header"/> with <paramref name="count"/> vertices: an armed
    ///     capture notes the record (the last one taken wins: the quad goes into the record taken last).</summary>
    public WriterCapture Took(nint header, int count) => Armed && header != 0 ? this with { Header = header, Before = count } : this;
}

internal static class WriterCaptureRules {
    /// <summary>After the writer: the range of vertices to move (start, 4), or null. Only when it took a record and
    ///     appended exactly one quad (count == before + 4); a nested writer that appended to the same record (before +
    ///     8) or a pool-exhausted return (no header) moves nothing (fails safe: the quad stays in the box).</summary>
    public static (int Start, int Count)? Range(WriterCapture c, int count_after) =>
        c.Header == 0 || c.Before < 0 || count_after != c.Before + 4 ? null : (c.Before, 4);

    /// <summary>Moves vertices [start, start + n) of a float3 position array by the shift (or collapses them to 0, 0).</summary>
    public static void Apply(Span<float> positions, int start, int n, GroupShift s) {
        for (int k = start; k < start + n; k++) {
            int i = k * 3;
            if (i + 1 >= positions.Length) { return; }
            if (s.Hidden) { positions[i] = 0f; positions[i + 1] = 0f; continue; }
            (positions[i], positions[i + 1]) = s.Apply(positions[i], positions[i + 1]);
        }
    }
}

/// <summary>The hand-cursor slots: each queued cursor keeps the group that was current when it was queued, and while
///     the cursors draw, draw n uses slot n's tag.</summary>
internal sealed class CursorSlots {
    public const int MAX = 4;
    public const int NONE = -1;
    private readonly int[] _tag = [NONE, NONE, NONE, NONE];
    private int _draw = -1;

    /// <summary>TOBtlSetCurPos queued one: the queue count went from <paramref name="before"/> to
    ///     <paramref name="after"/>; tag that slot with <paramref name="group"/>.</summary>
    public void Queued(int before, int after, int group) {
        if (after == before + 1 && before >= 0 && before < MAX) { _tag[before] = group; }
    }

    /// <summary>TOBtlDrawCursors starts; returns the previous draw index (restore it in <see cref="EndDraw"/>).</summary>
    public int BeginDraw() { int was = _draw; _draw = 0; return was; }

    /// <summary>TOBtlDrawCursors ended (it cleared the queue): every tag goes.</summary>
    public void EndDraw(int was) {
        _draw = was;
        for (int i = 0; i < MAX; i++) { _tag[i] = NONE; }
    }

    /// <summary>One TOMakePktShapeCursor call: the group to draw it under (NONE outside a cursor draw, for other
    ///     callers such as the save choice, or past the last slot).</summary>
    public int NextShape() {
        if (_draw < 0) { return NONE; }
        int slot = _draw++;
        return slot < MAX ? _tag[slot] : NONE;
    }
}
