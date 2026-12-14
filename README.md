# CornerNote

A Windows 11 quick-note app that opens from the top-left corner of your screen. Capture a thought, paste a screenshot, or check off a task, then press **Esc** to return to your work. Notes save locally beside the app.

[Editor guide](Editor.md) · [Changelog](CHANGELOG.md) · [Animation comparison video](CornerNote-Comparison.mp4)

## Start here

1. Keep `CornerNote.exe` and `CornerNote.Motion.dll` together in a writable folder on a Windows 11 x64 PC. Use matching files from the same build.
2. Run **CornerNote.exe**. It starts in the notification area. If the icon is hidden, open the taskbar's hidden icons menu.
3. Rest the pointer in the top-left corner of any monitor for about 180 ms, with no mouse button held. You can also click the tray icon.
4. Type in the note or press **Ctrl+N** for a new one. Leave the title blank to use the first meaningful line as the sidebar label. CornerNote saves after a short typing pause, about 450 ms. **Ctrl+S** saves immediately.
5. Press **Esc** to dismiss the note. To exit the background app, right-click the tray icon and choose **Quit CornerNote**.

## Choose how the window behaves

| Control | Quick mode | Expanded mode |
| --- | --- | --- |
| Switch to another app | Hides the note | Leaves the window open |
| Green button | Enlarges the window and adds a taskbar entry | Returns to quick mode |
| Yellow button | Hides the note | Minimizes to the taskbar |
| Red button | Hides the note | Hides the note |
| Hot corner | Opens on the pointer's monitor | Brings back the existing window, even if minimized |

The window follows the Windows light or dark theme. The toolbar pin controls whether the window stays on top. **Pin note** in the **…** menu puts a note in the sidebar's Pinned group. The two controls work independently.

## Write and organize

| Action | Shortcut or gesture |
| --- | --- |
| New note / search notes | **Ctrl+N** / **Ctrl+F** |
| Move from title to body | **Enter** |
| Select a word / the entire title | Double-click / triple-click in the title |
| Browse insert and formatting commands | Type `/` at the start of an empty paragraph |
| Create a list | Type `-`, `1.` or `[]` followed by a space |
| Toggle a task | Click its box or press **Ctrl+Enter** |
| Indent / outdent | **Tab** / **Shift+Tab** |
| Bold / italic / underline | **Ctrl+B** / **Ctrl+I** / **Ctrl+U** |
| Insert a link / paste plain text | **Ctrl+K** / **Ctrl+Shift+V** |
| Insert images | **Ctrl+Shift+A**, paste a screenshot, or drop files into the editor |
| Inspect a picture | Double-click it. Press **Esc** to return to the note |

The sidebar groups notes by modification day. Use the sidebar button to hide the list and the upper-left button to bring it back. Open **… → Recently Deleted** to find and restore a removed note.

For an older edit, open **Version history** at the bottom left. Choose a revision to preview it before restoring. A visit with edits records the opening and edit times. Further saves during that visit update the same revision. For more examples, see the [editor guide](Editor.md).

## Privacy and backups

**Back up the entire note library together.** Quit CornerNote first, then copy the following items to a private backup location.

| Item beside the executable | What to keep |
| --- | --- |
| `Quick Note.txt` | The original quick note |
| Everything beginning with `Quick Note.txt.` | Its formatting, history directory and state files |
| `CornerNote Library/` | Other notes, formatting, history, state and shared images in `Media/` |

The files are unencrypted. Keep the folder somewhere you control. A synced Documents folder may copy them to a cloud service. Moving only the executable can make the library appear empty. Restore the items above beside the executable while the app is closed. Keep shared images even after removing them from a note because older revisions may still use them.

**Pasting a web address can contact the destination site.** CornerNote requests a page title in the background. The request can include the URL path and query. Use **Ctrl+Shift+V** for private links. Click a titled link and choose **Show URL** to display the address again.

The repository's [ignore rules](.gitignore) exclude the data paths above. They do not encrypt files or protect copies saved elsewhere. Check `git status --short` and `git diff --cached --name-only` before sharing changes. Local Git hooks do not travel with a clone.

## Build from source

CornerNote uses C# and WPF on .NET Framework, with a native C++ DirectComposition and Direct3D 11 animation helper. The [build script](build.cmd) expects these tools on Windows x64.

- The 64-bit .NET Framework compiler and WPF assemblies under `%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319`.
- A 64-bit MinGW-w64 `g++` on PATH with C++17 support and Windows import libraries for DirectComposition, D3D11, DXGI and UUID.

Quit the running app before rebuilding. From PowerShell in the project folder, run the following commands.

```powershell
.\build.cmd
if ($LASTEXITCODE -eq 0) { .\CornerNote.exe }
```

The script writes both binaries into the project root. For testing, use a separate writable copy with synthetic notes. Quit the regular instance first because CornerNote allows one running instance per session.

## Source map

| Area | Files |
| --- | --- |
| Window, controls, hot corner and focus | [CornerNote.xaml](CornerNote.xaml), [CornerNote.cs](CornerNote.cs), [OutsideClick.cs](OutsideClick.cs) |
| Sidebar, storage and revisions | [Library.cs](Library.cs), [Notebook.cs](Notebook.cs), [History.cs](History.cs) |
| Formatting, tasks and slash commands | [Writing.cs](Writing.cs), [Commands.cs](Commands.cs) |
| Images and hyperlinks | [Images.cs](Images.cs), [Media.cs](Media.cs), [Links.cs](Links.cs), [WebTitles.cs](WebTitles.cs) |
| Caret and hover feedback | [CaretGlide.cs](CaretGlide.cs), [Feedback.cs](Feedback.cs) |
| Window transitions | [Motion.cs](Motion.cs), [Genie.cs](Genie.cs), [GenieCompositor.cpp](GenieCompositor.cpp) |

The sidebar uses WPF transforms in `Library.cs`. Whole-window transitions use the native animation helper. See the [development history](CHANGELOG.md) for how these paths evolved.
