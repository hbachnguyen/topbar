using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class CornerNote {
    // Store a portable reference in the text, RTF and revisions. Each bitmap is
    // written once, independently of display width and the number of edits.
    static readonly Regex PhotoRef = new Regex(@"!\[\[(cn-[a-f0-9]{64}\.png)\|([0-9]{1,4})\]\]");
    string MediaFolder { get { return Path.Combine(library,"Media"); } }
    sealed class Photo {
        public string FileName;
        public int Width;
        public BitmapSource Source;
        public string Token { get { return "![[" + FileName + "|" + Width + "]]"; } }
    }

    static BitmapSource DecodePhoto(Stream stream, int maxWidth) {
        var decoder = BitmapDecoder.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.None);
        var frame = decoder.Frames[0];
        if ((long)frame.PixelWidth * frame.PixelHeight > 80000000)
            throw new InvalidDataException("Picture is too large.");
        stream.Position = 0;
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.StreamSource = stream;
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        if (maxWidth > 0 && frame.PixelWidth > maxWidth) bitmap.DecodePixelWidth = maxWidth;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    BitmapSource ReadPhoto(string name,int maxWidth) {
        using (var stream = File.OpenRead(Path.Combine(MediaFolder,name)))
            return DecodePhoto(stream,maxWidth);
    }

    Photo StorePhoto(BitmapSource bitmap) {
        if (bitmap == null || (long)bitmap.PixelWidth * bitmap.PixelHeight > 80000000)
            throw new InvalidDataException("Picture is too large.");
        Directory.CreateDirectory(MediaFolder);
        string temp = Path.Combine(MediaFolder,Guid.NewGuid().ToString("N")+".tmp");
        string name;
        try {
            using (var stream = File.Create(temp)) {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                encoder.Save(stream);
                stream.Position = 0;
                using (var hash = SHA256.Create())
                    name = "cn-" + BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","").ToLowerInvariant() + ".png";
            }
            string dest = Path.Combine(MediaFolder,name);
            if (!File.Exists(dest)) File.Move(temp,dest);
        } finally {
            if (File.Exists(temp)) File.Delete(temp);
        }
        return new Photo {FileName=name, Width=Math.Min(540,bitmap.PixelWidth),
            Source=bitmap.PixelWidth>1600 ? ReadPhoto(name,1600) : bitmap};
    }

    static IEnumerable<Paragraph> Paragraphs(FlowDocument doc) {
        for (TextPointer pos=doc.ContentStart;pos!=null;pos=pos.GetNextContextPosition(LogicalDirection.Forward)) {
            if (pos.GetPointerContext(LogicalDirection.Forward)!=TextPointerContext.ElementStart) continue;
            var p=pos.GetAdjacentElement(LogicalDirection.Forward) as Paragraph;
            if (p!=null) yield return p;
        }
    }

    // WPF emits a single space for a non-image UI container in a text-range
    // clone. Substitute references in the detached copy to preserve live undo.
    FlowDocument ForStorage(FlowDocument live,TextRange fragment=null) {
        var slots = new List<Tuple<int,int,string>>();
        int index=0;
        bool legacyImages=false;
        foreach (var p in Paragraphs(live)) {
            if(fragment!=null && p.ContentEnd.CompareTo(fragment.Start)<0)continue;
            if(fragment!=null && p.ContentStart.CompareTo(fragment.End)>=0)break;
            var start=fragment!=null && p.ContentStart.CompareTo(fragment.Start)<0?fragment.Start:p.ContentStart;
            for (var pos=p.ContentStart;pos!=null && pos.CompareTo(p.ContentEnd)<0;
                 pos=pos.GetNextContextPosition(LogicalDirection.Forward)) {
                if (pos.GetPointerContext(LogicalDirection.Forward)!=TextPointerContext.EmbeddedElement) continue;
                if(fragment!=null && (pos.CompareTo(fragment.Start)<0 || pos.CompareTo(fragment.End)>=0))continue;
                var child=pos.GetAdjacentElement(LogicalDirection.Forward);
                if(child is Image)legacyImages=true;
                var host = child as ContentControl;
                if (host!=null && host.Tag is string && (IsTask(host) || PhotoRef.IsMatch((string)host.Tag))) slots.Add(Tuple.Create(index,new TextRange(start,pos).Text.Length,(string)host.Tag));
            }
            index++;
        }
        if (slots.Count==0) return live;
        var copy=new FlowDocument();
        string format=legacyImages?DataFormats.XamlPackage:DataFormats.Xaml;
        using (var data=new MemoryStream()) {
            (fragment ?? new TextRange(live.ContentStart,live.ContentEnd)).Save(data,format);
            data.Position=0;
            new TextRange(copy.ContentStart,copy.ContentEnd).Load(data,format);
        }
        var lines=Paragraphs(copy).ToArray();
        slots.Reverse();
        foreach (var slot in slots) {
            if (slot.Item1>=lines.Length) throw new IOException("Missing image paragraph.");
            var p=lines[slot.Item1];
            var span=new TextRange(AtOffset(p,slot.Item2),AtOffset(p,slot.Item2+1));
            if (span.Text!=" ") throw new IOException("Image position changed.");
            span.Text=slot.Item3;
        }
        return copy;
    }

    // TextRange.Text counts a soft return as CRLF and embedded controls as a space.
    static TextPointer AtOffset(Paragraph p,int offset) {
        for(var pos=p.ContentStart;pos!=null && pos.CompareTo(p.ContentEnd)<0;
            pos=pos.GetNextContextPosition(LogicalDirection.Forward)) {
            if(offset==0)return pos;
            var kind=pos.GetPointerContext(LogicalDirection.Forward);
            if (kind==TextPointerContext.Text) {
                int count=pos.GetTextRunLength(LogicalDirection.Forward);
                if(offset<=count)return pos.GetPositionAtOffset(Math.Max(0,offset));
                offset-=count;
            } else if(kind==TextPointerContext.EmbeddedElement) {
                if(--offset==0 && pos.Parent is InlineUIContainer)return ((InlineUIContainer)pos.Parent).ElementEnd;
            }
            else if(kind==TextPointerContext.ElementStart && pos.GetAdjacentElement(LogicalDirection.Forward) is LineBreak)
                offset-=2;
        }
        return p.ContentEnd;
    }

    // RTF can materialize the old inherited foreground on a section or run.
    // Allow the current theme to supply normal text color after reloading.
    static void RestoreInk(FlowDocument doc) {
        for(var pos=doc.ContentStart;pos!=null;pos=pos.GetNextContextPosition(LogicalDirection.Forward)) {
            if(pos.GetPointerContext(LogicalDirection.Forward)!=TextPointerContext.ElementStart)continue;
            var element=pos.GetAdjacentElement(LogicalDirection.Forward) as TextElement;
            if(element==null)continue;
            var hyperlink=element as Hyperlink;
            if(hyperlink!=null && AllowedLink(hyperlink.NavigateUri)) {
                PaintLink(hyperlink);
                continue;
            }
            var brush=element.ReadLocalValue(TextElement.ForegroundProperty) as SolidColorBrush;
            if(brush==null)continue;
            if(LinkAt(element.ContentStart)!=null) { element.ClearValue(TextElement.ForegroundProperty);continue; }
            Color color=brush.Color;
            if(color==Color.FromRgb(242,240,243) || color==Color.FromRgb(41,40,43) || color==Colors.Black || color==Colors.White)
                element.ClearValue(TextElement.ForegroundProperty);
        }
    }

    void ExpandPhotos(FlowDocument doc, RichTextBox editor) {
        RestoreInk(doc);
        ExpandTasks(doc,editor);
        if (!PlainText(doc).Contains("![[cn-")) return;
        var cache=new Dictionary<string,BitmapSource>();
        foreach(var p in Paragraphs(doc).ToArray()) {
            var matches=PhotoRef.Matches(ParagraphText(p));
            for(int i=matches.Count-1;i>=0;i--) {
                var match=matches[i];
                string file=match.Groups[1].Value;
                BitmapSource source;
                if(!cache.TryGetValue(file,out source)) {
                    try { source=ReadPhoto(file,1600); }
                    catch (Exception ex) { if(!ImageError(ex))throw; source=null; }
                    cache[file]=source;
                }
                var photo=new Photo {FileName=file, Width=int.Parse(match.Groups[2].Value), Source=source};
                var span=new TextRange(AtOffset(p,match.Index),AtOffset(p,match.Index+match.Length));
                if(span.Text!=match.Value)continue;
                span.Text="";
                AddPhoto(photo,span.Start,editor);
            }
        }
    }
}
