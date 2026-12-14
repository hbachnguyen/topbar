using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

partial class CornerNote {
    Hyperlink cardLink,pressedLink;
    readonly DispatcherTimer linkTimer=new DispatcherTimer {Interval=TimeSpan.FromSeconds(5)};

    static Hyperlink LinkAt(TextPointer position) {
        var node=position==null?null:position.Parent as FrameworkContentElement;
        while(node!=null && !(node is Paragraph)) {
            if(node is Hyperlink)return (Hyperlink)node;
            node=node.Parent as FrameworkContentElement;
        }
        return null;
    }
    static string LinkText(Hyperlink link) {
        return new TextRange(link.ContentStart,link.ContentEnd).Text;
    }
    static bool RawAddress(Hyperlink link) {
        string label=LinkText(link);
        return label==link.NavigateUri.OriginalString || label==link.NavigateUri.AbsoluteUri;
    }
    bool CurrentLink(Hyperlink link) {
        if(link==null || !AllowedLink(link.NavigateUri))return false;
        DependencyObject parent=link;
        while(parent is FrameworkContentElement) {
            if(parent==body.Document)return true;
            parent=((FrameworkContentElement)parent).Parent;
        }
        return false;
    }
    static void PaintLink(Hyperlink link) {
        link.SetResourceReference(TextElement.ForegroundProperty,"LinkInk");
        link.TextDecorations=TextDecorations.Underline;
        link.ToolTip=link.NavigateUri.OriginalString;
    }
    void LaunchLink(Uri uri) {
        if(!AllowedLink(uri))return;
        try {Process.Start(new ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true});}
        catch(System.ComponentModel.Win32Exception){stamp.Text="Could not open link";}
    }
    void SetupLinks() {
        var card=Part<Border>("linkPanel");
        linkTimer.Tick+=delegate {CloseLink();};
        card.MouseEnter+=delegate {linkTimer.Stop();};
        card.MouseLeave+=delegate {if(cardLink!=null)linkTimer.Start();};
        window.PreviewMouseDown+=delegate {if(!card.IsMouseOver)CloseLink();};
        window.SizeChanged+=delegate {CloseLink();};
        window.Closed+=delegate {linkTimer.Stop();};
        body.PreviewMouseWheel+=delegate {CloseLink();};
        body.SelectionChanged+=delegate {CloseLink();};
        body.TextChanged+=delegate {CloseLink();};
        body.PreviewMouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e) {
            pressedLink=Keyboard.Modifiers==ModifierKeys.None && e.ClickCount==1 ?
                LinkAt(body.GetPositionFromPoint(e.GetPosition(body),false)):null;
        };
        body.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent,new MouseButtonEventHandler(delegate(object s,MouseButtonEventArgs e){
            var link=pressedLink;pressedLink=null;
            if(link==null || !body.Selection.IsEmpty ||
                LinkAt(body.GetPositionFromPoint(e.GetPosition(body),false))!=link)return;
            body.Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(delegate {ShowLink(link);}));
        }),true);
        Part<Button>("visitLink").Click+=delegate {
            var link=cardLink;CloseLink();
            if(CurrentLink(link))LaunchLink(link.NavigateUri);
        };
        Part<Button>("copyLink").Click+=delegate {
            if(!CurrentLink(cardLink))return;
            try {Clipboard.SetText(cardLink.NavigateUri.OriginalString);CloseLink();}
            catch(ExternalException){stamp.Text="Clipboard unavailable";}
        };
        Part<Button>("linkLabel").Click+=delegate {
            var link=cardLink;CloseLink();
            if(body.IsReadOnly || !CurrentLink(link))return;
            if(RawAddress(link))RequestTitle(link,true);
            else SetLabel(link,link.NavigateUri.OriginalString);
        };
    }
    void CloseLink() {
        if(cardLink==null)return;
        linkTimer.Stop();
        cardLink=null;
        Part<Border>("linkPanel").Visibility=Visibility.Collapsed;
    }
    void ShowLink(Hyperlink link) {
        if(!CurrentLink(link) || !body.IsVisible || !window.IsActive || motionClosing ||
            previewOwner!=null || !link.ContentStart.HasValidLayout)return;
        Rect rect=link.ContentStart.GetCharacterRect(LogicalDirection.Forward);
        if(rect.IsEmpty || rect.Bottom<0 || rect.Top>body.ActualHeight)return;
        CloseLink();
        cardLink=link;
        var panel=Part<Border>("linkPanel");
        var host=Part<Grid>("noteSurface");
        var uri=link.NavigateUri;
        Part<TextBlock>("linkDomain").Text=uri.Scheme=="mailto"?"Email":uri.IdnHost;
        Part<Button>("visitLink").ToolTip=uri.OriginalString;
        var label=Part<Button>("linkLabel");
        label.Content=RawAddress(link)?"Use title":"Show URL";
        label.ToolTip=RawAddress(link)?"Look up the page title":"Replace the title with the original link";
        label.Visibility=body.IsReadOnly || uri.Scheme=="mailto" ||
            (RawAddress(link) && !WebTitles.CanRead(uri)) ? Visibility.Collapsed : Visibility.Visible;
        panel.Margin=new Thickness(0);
        panel.Visibility=Visibility.Visible;
        panel.Measure(host.RenderSize);
        var point=body.TranslatePoint(rect.BottomLeft,host);
        double x=Math.Max(8,Math.Min(point.X,host.ActualWidth-panel.DesiredSize.Width-10));
        double y=point.Y+6;
        if(y+panel.DesiredSize.Height>host.ActualHeight-8)y=point.Y-rect.Height-panel.DesiredSize.Height-6;
        panel.Margin=new Thickness(x,Math.Max(8,y),0,0);
        SoftReveal(panel,.91);
        linkTimer.Start();
    }
    bool PasteUrl(string value) {
        if(string.IsNullOrWhiteSpace(value))return false;
        string text=value.Trim();
        Uri address;
        if(text.IndexOfAny(new[]{' ','\r','\n','\t'})>=0 || !Uri.TryCreate(text,UriKind.Absolute,out address) ||
            !AllowedLink(address) || address.UserInfo.Length!=0 && address.Scheme!="mailto")return false;
        if(!body.Selection.IsEmpty) {
            if(body.Selection.Start.Paragraph!=body.Selection.End.Paragraph || SelectedPhoto(body)!=null)return false;
            ApplyLink(address);
            return true;
        }
        if(address.Scheme=="mailto")return false;
        var at=body.CaretPosition;
        var existing=LinkAt(at);
        if(existing!=null) {
            if(new TextRange(at,existing.ContentEnd).Text.Length==0)at=existing.ElementEnd;
            else return false;
        }
        Hyperlink link;
        body.BeginChange();
        try {
            link=new Hyperlink(new Run(text),at) {NavigateUri=address};
            PaintLink(link);
            body.CaretPosition=link.ElementEnd;
        } finally {body.EndChange();}
        RequestTitle(link);
        return true;
    }
    async void RequestTitle(Hyperlink link,bool explicitRequest=false) {
        var address=link.NavigateUri;
        string original=LinkText(link);
        var caption=await WebTitles.Lookup(address);
        if(string.IsNullOrWhiteSpace(caption) || caption==original || !CurrentLink(link) ||
            !body.IsVisible || !window.IsVisible || motionClosing || body.IsReadOnly || link.NavigateUri!=address ||
            LinkText(link)!=original || !body.Selection.IsEmpty || (!explicitRequest && LinkAt(body.CaretPosition)==link))return;
        bool adjacent=link.ElementEnd.Paragraph==body.CaretPosition.Paragraph &&
            new TextRange(link.ElementEnd,body.CaretPosition).Text.Length==0;
        SetLabel(link,caption);
        if(adjacent && body.IsKeyboardFocused)
            await body.Dispatcher.InvokeAsync(delegate {ShowLink(link);},DispatcherPriority.Loaded);
    }
    void SetLabel(Hyperlink link,string value) {
        body.BeginChange();
        try {
            bool inside=LinkAt(body.CaretPosition)==link;
            // TextRange.Text can replace the hyperlink itself when the range
            // spans its entire contents. Only change the runs inside it.
            var label=new Run(value);
            link.Inlines.Add(label);
            while(link.Inlines.FirstInline!=label)link.Inlines.Remove(link.Inlines.FirstInline);
            if(inside)body.CaretPosition=link.ElementEnd;
        } finally {body.EndChange();}
    }
}
