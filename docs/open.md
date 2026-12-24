# State on 2026-12-24 and what is open

Done: toolkit decision, project frame, six pages with view models and
strings in English and Simplified Chinese, fake data backend, helper with
a fixed command list, unit tests (pass on the Linux runner), CI workflow.

Open, in this order:

1. The Windows build (ARM64 and x64) has not passed yet; nothing has been
   started on Windows or on a board. XAML was written without a compiler.
2. Interface: not agreed with the script side. It has its own helper
   (`rktools-helper`, `set <id> <value> | reset <id>`) and a read-only CLI.
   Agree one helper and one grammar in `docs/interface.md`, then write the
   real backend; the window shows fixed data until then.
3. Review list in `~/Desktop/rockchip-tools-review.md` (W1 to W20) and the
   tests on local branch `review-tests`. Fixed so far: the helper refuses
   to run outside Program Files (W3, the access list of the folder is not
   checked yet), the navigation pane always shows text (W1). Not fixed:
   ids checked against fixed sets (W4), timeout and stderr (W5), two calls
   at once in the view models (W7), UI thread (W8), raw error codes in the
   InfoBar (W6), Hardware switches disabled (W2).
4. Result of an elevated command: stdout of a UAC started process cannot
   be read; see the proposal in `docs/interface.md`.
5. Setting ids: only `monitor_widget` is confirmed from the scripts.
6. Measure on a board: start time, picture with the basic display driver,
   1024x600 touch, 100 to 200 % scaling, Narrator.
7. Signing of the helper in CI, screenshots of each page, installer.
