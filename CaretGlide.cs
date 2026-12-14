using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

// Timing references: https://github.com/gwennlbh/smooth-cursorify and
// https://github.com/microsoft/vscode/blob/main/src/vs/editor/browser/viewParts/viewCursors/viewCursors.css
// Use a longer, gentler ease-out so single-letter movement stays visible at 60 Hz.
// Move WPF's existing drawn caret, never the selection or the editor contents.
internal sealed class CaretGlide {
    const double NormalMs=125;
    readonly TextBoxBase editor;

    readonly TranslateTransform shift=new TranslateTransform();
    readonly Stopwatch clock=Stopwatch.StartNew();
    UIElement caret;
    Vector destination;
    double fromX,started,lastInput=-1000,duration;
    bool waiting,active,composing,typed;

    internal CaretGlide(TextBoxBase input) {
        editor=input;
        editor.PreviewTextInput+=PreviewText;
        TextCompositionManager.AddPreviewTextInputStartHandler(input,delegate(object s,TextCompositionEventArgs e) {
            composing=e.TextComposition.AutoComplete==TextCompositionAutoComplete.Off;
            if(composing)Stop();
        });
        editor.TextChanged+=delegate {
            if(typed) { typed=false; Begin(); }
        };
        editor.PreviewKeyDown+=delegate(object sender,KeyEventArgs e) {
            if(e.Key==Key.Back && Keyboard.Modifiers==ModifierKeys.None && !composing)typed=EmptySelection();
            else if(e.Key==Key.Left || e.Key==Key.Right || e.Key==Key.Up || e.Key==Key.Down ||
                    e.Key==Key.Home || e.Key==Key.End || e.Key==Key.Delete || e.Key==Key.Enter ||
                    e.Key==Key.Tab || e.Key==Key.Escape || e.Key==Key.PageDown || e.Key==Key.PageUp ||
                    (Keyboard.Modifiers & ModifierKeys.Control)!=0)Stop();
        };
        editor.SelectionChanged+=delegate {if(active && !EmptySelection())Stop();};
        editor.PreviewMouseDown+=delegate {Stop();};
        editor.PreviewMouseWheel+=delegate {Stop();};
        editor.LostKeyboardFocus+=delegate {composing=false;Stop();caret=null;lastInput=-1000;};
        editor.IsVisibleChanged+=delegate {if(!editor.IsVisible)Stop();};
        editor.Unloaded+=delegate {Stop();caret=null;};
        editor.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler(delegate(object s,ScrollChangedEventArgs e){
            if(e.VerticalChange!=0 || e.HorizontalChange!=0)Stop();
        }));
    }

    void PreviewText(object sender,TextCompositionEventArgs e) {
        bool wasComposing=composing;
        composing=false;
        if(wasComposing || e.Text.Length!=1 || char.IsControl(e.Text[0])) { Stop();return; }
        typed=EmptySelection();
    }
    bool EmptySelection() {
        var plain=editor as TextBox;
        return plain!=null ? plain.SelectionLength==0 : ((RichTextBox)editor).Selection.IsEmpty;
    }
    // Locate just the caret adorner through public WPF visual APIs. A template
    // or framework without this visual keeps its normal caret unchanged.
    UIElement FindCaret() {
        var scroll=editor.Template==null?null:editor.Template.FindName("PART_ContentHost",editor) as ScrollViewer;
        var content=scroll==null?null:scroll.Content as UIElement;
        if(content==null)return null;
        var layer=AdornerLayer.GetAdornerLayer(content);
        var adorners=layer==null?null:layer.GetAdorners(content);
        if(adorners==null)return null;
        foreach(var adorner in adorners) {
            if(adorner.GetType().Name!="CaretElement" || VisualTreeHelper.GetChildrenCount(adorner)!=1)continue;
            var visual=VisualTreeHelper.GetChild(adorner,0) as UIElement;
            if(visual!=null && visual.GetType().Name=="CaretSubElement" && visual.IsVisible)
                return visual;
        }
        return null;
    }

    void Begin() {
        if(!editor.IsKeyboardFocused || editor.IsReadOnly || !EmptySelection() ||
            !SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast) {Stop();return;}
        var visual=FindCaret();
        if(visual==null || (visual.RenderTransform!=shift && !visual.RenderTransform.Value.IsIdentity)) {
            Stop();return;
        }
        if(visual!=caret || visual.RenderTransform!=shift) {
            Stop();
            caret=visual;
            caret.RenderTransform=shift;
        }
        double now=clock.Elapsed.TotalMilliseconds;
        // Text has already changed, but WPF hasn't arranged the new caret yet.
        // Continue from the position actually displayed on the previous frame.
        destination=VisualTreeHelper.GetOffset(caret);
        fromX=destination.X+shift.X;
        duration=Math.Min(NormalMs,Math.Max(80,(now-lastInput)*1.05));
        started=lastInput=now;
        waiting=true;
        if(!active) {
            active=true;
            // Apply the initial offset before WPF paints the new layout.
            editor.LayoutUpdated+=Frame;
            CompositionTarget.Rendering+=Frame;
        }
    }
    void Frame(object sender,EventArgs e) {
        if(!active)return;
        if(!editor.IsKeyboardFocused || !caret.IsVisible || !caret.IsDescendantOf(editor) ||
           caret.RenderTransform!=shift) {Stop();return;}
        var target=VisualTreeHelper.GetOffset(caret);
        double elapsed=clock.Elapsed.TotalMilliseconds-started;
        if(elapsed>=duration || Math.Abs(target.Y-destination.Y)>.5) {Stop();return;}
        if(waiting) {
            if(Math.Abs(target.X-destination.X)<.01)return;
            if(Math.Abs(target.X-destination.X)>Math.Max(24,editor.FontSize*1.6)) {Stop();return;}
            destination=target;
            waiting=false;
        } else if(Math.Abs(target.X-destination.X)>.01) {Stop();return;}
        double remaining=1-elapsed/duration;
        double delta=(fromX-target.X)*remaining*remaining;
        if(Math.Abs(delta)<.06) {Stop();return;}
        shift.X=delta;
    }
    void Stop() {
        if(active) {
            editor.LayoutUpdated-=Frame;
            CompositionTarget.Rendering-=Frame;
        }
        typed=false;
        active=false;
        waiting=false;
        shift.X=0;
    }
}
