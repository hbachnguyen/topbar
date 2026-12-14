# CornerNote editor

## Capture and keep writing

Paste a screenshot with Ctrl+V, drop picture files onto the text, or use the picture button (Ctrl+Shift+A). You can select several files in one go. Inserting in the middle of a sentence moves the remaining text below the picture. The caret lands under the last image.

| To do this | Use |
| --- | --- |
| Resize | Hover and drag the lower-right grip, or right-click for Small, Medium or Fit to width |
| Inspect an image | Double-click, or select it and press Space. Click the preview to switch between Fit and 100%. Esc returns to the note |
| Edit an image as a unit | Click once, then Ctrl+C, Ctrl+X, Backspace or Delete. Ctrl+Z undoes a deletion |
| Copy multiple paragraphs with pictures | Select and copy as usual. Paste into the body of another CornerNote note |
| Find notes with images | Search for `Image`. Text containing the word is included too |

## Type without opening a toolbar

Start an empty paragraph with `/`. Type to filter, use ↑ or ↓ to move and Enter or Tab to choose. Esc dismisses suggestions and keeps the text. A slash in a URL, date or sentence stays literal. Try `/im`, `/ch`, `/h`, `/qu`, `/co` or `/li`.

| To do this | Use |
| --- | --- |
| Create a heading | Ctrl+Shift+1, 2 or 3. Enter at the end returns to body text. Ctrl+Shift+0 resets the paragraph |
| Create a list | Start with `-`, `*`, `1.`, `[]` or `[x]` and a space. Enter continues, Enter on an empty item exits |
| Check an item | Ctrl+Enter or click the box. Ctrl+Enter also makes a paragraph a task |
| Change indentation | Tab or Shift+Tab |
| Format as you write | Wrap words in `**bold**`, `*italic*`, `~~strike~~` or `==highlight==`, then press Space |
| Paste clean text | Ctrl+Shift+V |
| Make a link | Select words in one paragraph and paste an HTTP, HTTPS or mailto address over them, or use Ctrl+K |

## Page titles and links

Paste a single web address into the note body. It becomes clickable immediately. CornerNote requests the public page in the background to read its title. Click the link to see the destination, open it, copy the original address or choose **Show URL**. Click the raw address and choose **Use title** to look it up again. Ctrl+click opens the destination directly. Pasting over selected words keeps those words as the label.

The destination site receives a request for the pasted address, including the path and query. The lookup uses no browser cookies or account credentials. CornerNote skips local addresses, unusual ports and some sensitive URL patterns. **Use Ctrl+Shift+V for private links** to paste plain text without a lookup. Unavailable titles leave the URL visible. Reopening a note does not automatically request saved links.

## What shaped the design

- **Apple Notes** keeps image inspection separate from writing. The [attachment menu screenshots](https://appleinsider.com/inside/macos-sonoma/tips/how-to-view-apple-notes-attachments-in-small-view-in-macos-sonoma), [MacMost walkthrough guide](https://macmost.com/15-mac-notes-tips.html) and [discussion about unpredictable sizes](https://www.reddit.com/r/AppleNotesGang/comments/1htgj8e/) informed a bounded default width and temporary preview. [Apple's attachment guide](https://support.apple.com/guide/notes/add-photos-pdfs-and-more-not95edd2813/mac) covers drag and multi-file insertion.
- **Obsidian** offers [local attachments](https://help.obsidian.md/attachments). People also want [repeatable sizes](https://www.reddit.com/r/ObsidianMD/comments/1vtayaz/how_do_you_manually_size_images_in_the_new_update/) and [keyboard editing alongside resize handles](https://forum.obsidian.md/t/restore-keyboard-text-editing-behaviors-for-images-in-live-preview-delete-copy-cut-multi-select/114621). Only the corner grip resizes the image. Clicking the rest selects it.
- **Notion** makes commands discoverable as you type. The [visual guide](https://thomasjfrank.com/a-guide-to-editing-and-formatting-text-in-notion-notion-fundamentals/), [shortcuts](https://www.notion.com/help/keyboard-shortcuts) and [reports of slash commands interrupting writing](https://www.reddit.com/r/Notion/comments/imw1m7/slash_command_getting_in_the_way_of_typing_it/) informed the small filtered menu and its narrow trigger.

YouTube references checked through descriptions and chapter listings include [MacMost on Notes](https://www.youtube.com/watch?v=RBK2Q3KP9sA), [Obsidian for Noobs on resizing](https://www.youtube.com/watch?v=2D3EFUiAU9E) and [Thomas Frank on Notion editing](https://www.youtube.com/watch?v=6bzdZyE3whE). The forum and Reddit posts describe individual experiences.

## Files and limitations

Keep `CornerNote Library/Media` with your notes and history when backing up or moving the app. Imported images are local PNG snapshots. Identical PNG data shares a file. A note stores the filename and width in an embed reference. Width zero means fit the editor. Resizing leaves the stored pixels alone. A missing file shows an unavailable placeholder, preserving its reference.

Images remain on disk after removal from a note because older versions or other notes may reference them. The folder is excluded by this project's Git ignore rules. Files are unencrypted. Animated and multipage pictures use the first frame. Copying one image sends a bitmap to the clipboard. Mixed selections use a CornerNote format for rich content and a text fallback with [Image] markers for other apps.
