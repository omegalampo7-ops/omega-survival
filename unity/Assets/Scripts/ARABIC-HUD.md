# Arabic in the HUD - read before adding any Arabic text

The HUD is drawn with Unity's legacy IMGUI. That path does no text shaping, so the game
shapes Arabic itself (`Assets/Scripts/ArabicUI.cs`, `Ar.Fix`) and draws presentation forms.

Two rules, both learned the hard way on 26 Dec 2026 (WebGL builds #24-#27):

1. **Never let a HUD label wrap.** A wrapped Arabic line draws as two lines stacked inside a
   short rect and reads as unjoined letters. Every HUD GUIStyle now sets `wordWrap = false`
   (commit `0821d95`). Not verified in a build yet - Unity's free build minutes ran out.

2. **If a label still renders unjoined, use a sprite.** `tools/make_hud_words.py` renders each
   word with FreeType/raqm (real shaping) into `Assets/Resources/HudWords/*.png` on a shared
   52 px baseline; numbers stay ordinary text. Any NEW Arabic string must be added to that
   script's `WORDS` map and regenerated before it ships - never hand-drawn.

The sprite path is proven offline (a PIL preview of "health / depth" renders joined and
correct) but has not been shipped in a build yet.

## Quest strings (closed set - 6)

QuestChop, QuestCraftTable, QuestPlaceTable, QuestDig, QuestPickaxe, QuestDone in
`Assets/Scripts/ArabicUI.cs`. Toasts are a separate set of 11. If either set grows, the new
strings must go through the sprite generator too.
