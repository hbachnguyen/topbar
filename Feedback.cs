using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;

partial class CornerNote {
    // Fade only the hover fill. Text, button geometry and hit targets stay put.
    static void SetupSoftMotion() {
        foreach(Type type in new[]{typeof(Button),typeof(MenuItem),typeof(ListBoxItem)}) {
            EventManager.RegisterClassHandler(type,Mouse.MouseEnterEvent,new MouseEventHandler(SoftHover),true);
            EventManager.RegisterClassHandler(type,Mouse.MouseLeaveEvent,new MouseEventHandler(SoftHover),true);
        }
        EventManager.RegisterClassHandler(typeof(ContextMenu),ContextMenu.OpenedEvent,
            new RoutedEventHandler(delegate(object sender,RoutedEventArgs e){SoftReveal((ContextMenu)sender,.93);}));
    }
    static void SoftHover(object sender,MouseEventArgs args) {
        var control=(Control)sender;
        if(control.Template==null)return;
        var overlay=control.Template.FindName("softHover",control) as Border;
        if(overlay==null)return;
        double from=overlay.Opacity, to=control.IsMouseOver?1:0;
        overlay.BeginAnimation(UIElement.OpacityProperty,null);
        overlay.Opacity=to;
        if(SystemParameters.ClientAreaAnimation && Math.Abs(from-to)>.01)
            Fade(overlay,from,to,to==1?72:88);
    }
    static void SoftReveal(UIElement element,double start) {
        if(SystemParameters.ClientAreaAnimation)Fade(element,start,1,85);
    }
    static void Fade(UIElement element,double from,double to,int ms) {
        var animation=new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(ms)){
            FillBehavior=FillBehavior.Stop,
            EasingFunction=new QuadraticEase {EasingMode=EasingMode.EaseOut}};
        element.BeginAnimation(UIElement.OpacityProperty,animation,HandoffBehavior.SnapshotAndReplace);
    }
}
