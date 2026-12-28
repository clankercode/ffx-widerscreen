# Widerscreen sample

A consumer of [Widerscreen's public API](../docs/api.md), and the source of every code example in that page: each
snippet sits between `// docs:<id> begin` and `// docs:<id> end` markers in `SampleModule.cs`.

It is a mod like any other (`xertrov.widerscreen-sample`), for FINAL FANTASY X HD Remaster (Steam build 25501027)
on Fahrenheit 1.1.0. The solution builds it into `artifacts/deploy/rel/mods/xertrov.widerscreen-sample/`. It
references Widerscreen to compile, and does not ship it.

With Widerscreen loaded it:

- moves the battle party list up by 60 UI units (`sample.move_hud`);
- keeps one room at 16:9 (`sample.pillarbox_room`, default 93: Djose Highroad);
- draws the label "widerscreen sample" at the top right, anchored like the turn-order list (`sample.overlay`);
- with `sample.quad_counter` on, hooks `graphicFontDraw` and logs how many glyphs each UI group drew;
- with `sample.patch_demo` on, registers a patch of its own: a reserved byte of the image's header, which nothing
  reads while the game runs.

Without Widerscreen it logs one line and does nothing.

## Install

1. Build: `dotnet build Xertrov.Widerscreen.slnx -c Release`.
2. Copy `artifacts/deploy/rel/mods/xertrov.widerscreen-sample/` into Fahrenheit's `mods/` folder, next to
   `xertrov.widerscreen/` (a Widerscreen release also carries it as its own zip).
3. Enable it in the launcher's mod list, **above** Widerscreen (the launcher loads the list from the bottom up). Without
   the launcher: add `xertrov.widerscreen-sample` on its own line in `mods/loadorder`, after `xertrov.widerscreen`.

## Changing an example

Edit `SampleModule.cs`, then run `python3 -I scripts/docs-snippets.py` to rewrite the page's snippets. The test
suite fails while the page and the sample differ.

`init` and `render_imgui` run with or without Widerscreen, so they may not use one of its types: the reference is
compile-only, and a method that uses a missing type fails to compile at run time ([docs/api.md, section 2]
(../docs/api.md#2-referencing-widerscreen)). They read a `bool` and call a never-inlined method whose signature is
type-free (`start()`, `draw_overlay()`); a test reads the source for that.

The sample uses the public API only: every Widerscreen type it names is in `Xertrov.Widerscreen.Api`, except the
module type it takes with `FhModuleHandle`. Keep it that way; a test checks.
