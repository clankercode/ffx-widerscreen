using Xunit;
using Xertrov.Widerscreen;

namespace Xertrov.Widerscreen.Tests;

/// <summary>Review L5: the writer capture and cursor-slot rules.</summary>
public class CaptureTests {
    private static readonly GroupShift Move = new(-320f, 0f, 1f, -960f, 0f, false);

    [Fact]
    public void an_append_of_four_moves_those_four() {
        WriterCapture c = WriterCapture.ArmedEmpty.Took(0x1000, 8);
        Assert.Equal((8, 4), WriterCaptureRules.Range(c, 12));
        float[] pos = new float[12 * 3];
        for (int i = 0; i < 12; i++) { pos[i * 3] = 100f; pos[i * 3 + 1] = 5f; }
        WriterCaptureRules.Apply(pos, 8, 4, Move);
        for (int i = 0; i < 8; i++) { Assert.Equal(100f, pos[i * 3]); }          // earlier vertices untouched
        for (int i = 8; i < 12; i++) { Assert.Equal(-220f, pos[i * 3]); Assert.Equal(5f, pos[i * 3 + 1]); }
    }

    [Fact]
    public void an_append_of_eight_or_none_moves_nothing() {
        WriterCapture c = WriterCapture.ArmedEmpty.Took(0x1000, 8);
        Assert.Null(WriterCaptureRules.Range(c, 16));                          // a nested writer used the same record
        Assert.Null(WriterCaptureRules.Range(c, 8));                           // nothing appended
    }

    [Fact]
    public void a_pool_exhausted_or_unarmed_capture_moves_nothing() {
        Assert.Null(WriterCaptureRules.Range(WriterCapture.ArmedEmpty, 4));    // GetMenuVertexInfo gave no record
        WriterCapture unarmed = WriterCapture.None.Took(0x1000, 0);
        Assert.Equal(0, unarmed.Header);                                       // outside a writer: not noted
        Assert.Null(WriterCaptureRules.Range(WriterCapture.ArmedEmpty.Took(0, 4), 8));
    }

    [Fact]
    public void the_last_record_taken_wins() {
        WriterCapture c = WriterCapture.ArmedEmpty.Took(0x1000, 8).Took(0x2000, 20);
        Assert.Equal(0x2000, c.Header);
        Assert.Equal((20, 4), WriterCaptureRules.Range(c, 24));
    }

    [Fact]
    public void hidden_collapses_and_apply_stays_in_bounds() {
        float[] pos = [5f, 6f, 1f, 7f, 8f, 1f];
        WriterCaptureRules.Apply(pos, 0, 4, GroupShift.Identity with { Hidden = true });   // only 2 vertices there
        Assert.Equal([0f, 0f, 1f, 0f, 0f, 1f], pos);
    }

    [Fact]
    public void cursor_slots_take_the_group_at_queue_time() {
        var s = new CursorSlots();
        s.Queued(0, 1, 3);
        s.Queued(1, 2, 7);
        s.Queued(2, 2, 9);                                                     // nothing queued: no tag
        int was = s.BeginDraw();
        Assert.Equal(3, s.NextShape());
        Assert.Equal(7, s.NextShape());
        Assert.Equal(CursorSlots.NONE, s.NextShape());
        Assert.Equal(CursorSlots.NONE, s.NextShape());
        Assert.Equal(CursorSlots.NONE, s.NextShape());                         // past the 4 slots
        s.EndDraw(was);
        Assert.Equal(CursorSlots.NONE, s.NextShape());                         // outside a draw: other callers
        s.BeginDraw();
        Assert.Equal(CursorSlots.NONE, s.NextShape());                         // the tags were cleared
    }

    [Fact]
    public void a_skipped_cursor_draw_keeps_order_and_bad_counts_are_ignored() {
        var s = new CursorSlots();
        for (int i = 0; i < 4; i++) { s.Queued(i, i + 1, 10 + i); }
        s.Queued(4, 5, 99);                                                    // a 5th: beyond the queue
        s.Queued(-1, 0, 98);
        s.BeginDraw();
        Assert.Equal([10, 11, 12, 13], new[] { s.NextShape(), s.NextShape(), s.NextShape(), s.NextShape() });
    }
}
