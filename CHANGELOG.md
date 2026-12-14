# CornerNote changelog

[README](README.md) · [Editor guide](Editor.md)

This history follows the surviving Git commits from the first prototype onward, newest first. Dates use the local development calendar. Short hashes identify commits in the cleaned history. The original commit titles are preserved because the project has no numbered releases.

## Unreleased — December 14, 2026

### Sidebar motion and controls

- Moved **Show sidebar** to the left of the editor toolbar, inset 12 device-independent pixels. Formatting tools stay centered when the sidebar closes.
- Replaced the 160 ms width animation with a 235 ms full slide using WPF render transforms and sine easing. The editor changes layout at a transition boundary instead of rewrapping the text on every frame.
- Kept the toolbar and timestamp centered over the visible portion of the editor by compensating for half the slide distance.
- Added shorter partial transitions, reversal from the current position, protection against stale completion callbacks and immediate changes when Windows animations are disabled.
- Checked three open/close cycles in an isolated build, including a mid-slide reversal. Verified the final widths and button position. Displayed frame intervals were not measured.

## December 14, 2026

### Smooth Type Animation · `f60d6c8`

- Added an animated caret to the title and rich-text body. Text appears immediately while the visible caret eases into position. Backspace also uses the glide.
- Tuned the duration from an initial 38–80 ms through a stronger 95–145 ms trial to **80–125 ms**. Faster typing shortens the glide.
- Cancelled motion on selection, scrolling, navigation, line changes and focus loss. Preserved the normal caret during composition, high contrast and reduced motion, or when the WPF caret visual is unavailable.

### Repository privacy cleanup

- Removed personal note data from the tracked tree and rewrote affected historical snapshots. The cleanup preserved app files and kept local notes on disk.
- Verified all 12 snapshots that existed at cleanup time in a fresh GitHub download. None of the 25 previously tracked personal paths or their private file contents were present. The smooth typing commit came later.
- Verified ordinary staging excluded local data. Added local pre-commit and pre-push checks in the development checkout. Those hooks are not distributed by cloning the project.
- Rewriting history cannot remove copies someone already downloaded or guarantee removal from third-party caches.

### Polishing · `87536ad`

**Writing and navigation**

- Replaced text-only task markers with clickable checkboxes. Existing markers become interactive when loaded. Added keyboard toggling, task indentation and more consistent Enter and Backspace behavior.
- Added heading shortcuts, a return to body text after headings and refinements to slash commands, image handling and clipboard behavior.
- Derived missing sidebar titles from the first meaningful line. Removed list markers from previews, avoided repeated headings and added fallback labels for pictures and checklists.
- Kept the current note accessible if edits move it outside the active search. Cleared title undo history when switching notes so Undo cannot bring in a different note's title.

**Links and visual feedback**

- Made pasted web addresses clickable immediately and added background page-title lookup. A link menu can open or copy the destination, show the address or request the page title again.
- Preserved selected words when pasting a link over them. Added a plain-text paste route that skips lookup. Saved links do not trigger fresh requests when reopening a note.
- Added subtle fades for button, menu and note-row hover states, context menu opening and switching notes.

### Image Update · `e8e8d75`

- Added screenshot paste, file drops and multi-file insertion from the toolbar or **Ctrl+Shift+A**. The caret lands below the inserted images.
- Added drag resizing, size presets, image selection, copy, cut, deletion and undo. Added a larger preview with fit and actual-size views.
- Stored local PNGs in a shared media directory. Identical image data can reuse a file. Resizing changes the display width while preserving the stored pixels.
- Preserved image references through saving, mixed text-and-image clipboard operations, history previews and restoration. Missing images retain a placeholder.
- Added a searchable slash command menu with keyboard navigation for images, tasks, headings, lists, quotes, code, links and body text.
- Added the [editor guide](Editor.md) with workflows, storage details and limitations.

## December 13, 2026

### Update 6 · `7f13a45`

- Extended the native animation path to the green-button zoom and return transition. Separated rectangular resize geometry from the curved Genie effect.
- Changed taskbar registration to avoid hiding and showing the WPF window during mode switches. Added interruption handling for zoom transitions.
- Added repository ignore rules for the original quick note, its companion files and the note library. Previously tracked files required the later history cleanup.

### Animation Update · `8c7ee57`

- Added the C++ DirectComposition and Direct3D 11 helper, the native motion DLL and a MinGW-w64 build step.
- Prepared sampled strip geometry for Windows to animate. Redistributed progress along the curved path to reduce the jump in the middle of the motion.
- Set full opening and closing motion to 330 ms. Added a handoff between the temporary image and the live editor to cover repaint delays, with a WPF fallback.

### Animation Update · `f916015`

- Introduced the curved Genie transition between the top-left hot corner and the centered editor. The first implementation drew the sheet in WPF using 88 strips.
- Added the [animation comparison video](CornerNote-Comparison.mp4). It documents this stage of development and predates the native compositor update.

### Temp · `f2cd4fb`

- Preserved this checkpoint in the timeline. There is no app-file difference from the preceding commit in the cleaned history.

## December 10, 2026

### Update 5 · `209d3a3`

- Added version history with opening and edit timestamps, revision previews and restoration. Placed history and back controls at the bottom left.
- Added an expanded window mode with a taskbar entry and a centered, larger window. The green button toggles modes. Yellow minimizes the expanded window, and the hot corner brings it back.
- Refined quick-mode dismissal on focus loss and app switching. Expanded mode stays open when another app takes focus.
- Added triple-click selection of the entire title while retaining double-click word selection. Refined title and body alignment, window-control glyphs and hover states.

### Update 4 · `2040b14`

- Applied themed editing menus to the title, body and search field. Updated tray menu colors and hover feedback for light and dark themes.
- Paused theme polling while hidden. Updated individual sidebar previews without rebuilding the full list when order and grouping stayed the same.
- Adjusted text saving and editor handling to improve consistency.

## December 9, 2026

### Update 3 · `4547d13`

- Added the app icon and notification-area access. A tray click opens CornerNote. The tray menu provides Open and Quit commands.

### Update 2 · `8d294b2`

- Added search, pinned notes, Recently Deleted and restoration. Introduced the rich-text editor with stored formatting, text sizes and formatting commands.
- Added typed shortcuts for lists, task markers, headings, quotes and inline formatting. Added link insertion, list continuation and indentation controls.
- Separated window motion and outside-click handling from the main window code. Expanded focus handling for the hot-corner workflow.

### Update 1 · `016cf0c`

- Replaced the Topline status-bar prototype with the first CornerNote app. Introduced the C# WPF window, top-left hot corner, centered editor, Escape dismissal and Windows light and dark themes.
- Added local note files, title and body editing, saving, a collapsible sidebar grouped by day, note switching and new-note shortcuts.

### Initial · `fa2a6c3`

- Started with **Topline**, a Windows status-bar experiment with Wi-Fi, battery, volume, notifications, date and time. This is the repository's starting point. CornerNote first appeared in Update 1.
