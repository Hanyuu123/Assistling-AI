using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using RectI=System.Drawing.Rectangle;
using Pt=System.Drawing.Point;

namespace Assistant {
 internal partial class Companion {
    bool expanded,changingLook;
    RectI layoutArea;
    double layoutDpi,orbScale=1;
    double centreX,centreY;
    bool previewing;
    void RememberCentre(){
        centreX=orb.Left+orb.Width/2;centreY=orb.Top+orb.Height/2;
    }
    Slider iconSlider,sizeSlider,fadeSlider;
    CheckBox darkToggle;
    bool? theme;
    void Theme(bool dark){
        if(theme==dark)return;
        theme=dark;
        panel.Resources["Ink"]=Paint(dark?"#F4F5FF":"#21233D");
        panel.Resources["Soft"]=Paint(dark?"#BFC4DB":"#626780");
        panel.Resources["Purple"]=Paint(dark?"#C2AEFF":"#6546D8");
        panel.Resources["Card"]=Paint(dark?"#202234":"#FFFFFF");
        panel.Resources["FieldBg"]=Paint(dark?"#303349":"#F3F4F9");
        panel.Resources["TabBg"]=Paint(dark?"#32354B":"#F1F1F8");
        panel.Resources["TabFg"]=Paint(dark?"#CFD2E4":"#605F79");
        panel.Resources["Monitor"]=Paint(dark?"#C7CBE5":"#656987");
        panel.Resources["Active"]=Paint(dark?"#6CF4C0":"#078069");
        panel.Resources["CF1F3F7"]=Paint(dark?"#303349":"#F1F3F7");
        panel.Resources["CF2F2FA"]=Paint(dark?"#303349":"#F2F2FA");
        panel.Resources["CF3F4F9"]=Paint(dark?"#303349":"#F3F4F9");
        panel.Resources["CF5F4FC"]=Paint(dark?"#303349":"#F5F4FC");
        panel.Resources["CF7F7FC"]=Paint(dark?"#303349":"#F7F7FC");
        panel.Resources["CF0EDFF"]=Paint(dark?"#393455":"#F0EDFF");
        panel.Resources["CF1EEFF"]=Paint(dark?"#393455":"#F1EEFF");
        panel.Resources["CF2EFFF"]=Paint(dark?"#393455":"#F2EFFF");
        panel.Resources["CEDE9FC"]=Paint(dark?"#393455":"#EDE9FC");
        panel.Resources["CE5DDFD"]=Paint(dark?"#504770":"#E5DDFD");
        panel.Resources["C20243C"]=Paint(dark?"#F1F3FF":"#20243C");
        panel.Resources["C583BBC"]=Paint(dark?"#C5B5FF":"#583BBC");
        panel.Resources["C5A3AC5"]=Paint(dark?"#C5B5FF":"#5A3AC5");
        panel.Resources["C6144C8"]=Paint(dark?"#C5B5FF":"#6144C8");
        panel.Resources["C6443C9"]=Paint(dark?"#C5B5FF":"#6443C9");
        panel.Resources["C6757A1"]=Paint(dark?"#C5B5FF":"#6757A1");
        panel.Resources["C7655EE"]=Paint(dark?"#C5B5FF":"#7655EE");
        panel.Resources["C656987"]=Paint(dark?"#CCD0E8":"#656987");
        panel.Resources["C676D86"]=Paint(dark?"#CCD0E8":"#676D86");
        panel.Resources["C74798C"]=Paint(dark?"#CCD0E8":"#74798C");
        panel.Resources["C74798D"]=Paint(dark?"#CCD0E8":"#74798D");
        panel.Resources["C797997"]=Paint(dark?"#CCD0E8":"#797997");
        panel.Resources["C7D8096"]=Paint(dark?"#CCD0E8":"#7D8096");
        panel.Resources["C807A9E"]=Paint(dark?"#CCD0E8":"#807A9E");
        panel.Resources["CDDD9F0"]=Paint(dark?"#474B65":"#DDD9F0");
        panel.Resources["CE5E5F2"]=Paint(dark?"#474B65":"#E5E5F2");
        panel.Resources["CE8E6F4"]=Paint(dark?"#474B65":"#E8E6F4");
        panel.Resources["CE9E9F2"]=Paint(dark?"#474B65":"#E9E9F2");
        panel.Resources["CA33953"]=Paint(dark?"#FF9CAF":"#A33953");
        panel.Resources["CAD354B"]=Paint(dark?"#FF9CAF":"#AD354B");
        panel.Resources["CB43448"]=Paint(dark?"#FF9CAF":"#B43448");
        panel.Resources["CFFF0F1"]=Paint(dark?"#51293D":"#FFF0F1");
        panel.Resources["C187463"]=Paint(dark?"#6BF2BE":"#187463");
        panel.Resources["C714FE4"]=Paint(dark?"#A88BFF":"#714FE4");
    }
    Brush Backdrop(double fade){
        Brush brush=((Brush)panel.Resources["Card"]).Clone();
        brush.Opacity=1-fade/100;
        return brush;
    }
    RectI CurrentArea(){
        if(double.IsNaN(orb.Left)||double.IsNaN(orb.Top))return Forms.Screen.PrimaryScreen.WorkingArea;
        return Forms.Screen.FromPoint(new Pt((int)((orb.Left+orb.Width/2)*dpi),(int)((orb.Top+orb.Height/2)*dpi))).WorkingArea;
    }
    void InitAppearance(){
        prefs.UiSize=(int)Clamp(prefs.UiSize,70,150);
        prefs.Transparency=(int)Clamp(prefs.Transparency,0,75);
        prefs.IconSize=(int)Clamp(prefs.IconSize??prefs.UiSize,70,150);
        iconSlider=Get<Slider>("IconSlider");darkToggle=Get<CheckBox>("DarkMode");
        iconSlider.ValueChanged+=delegate{PreviewLook();};
        darkToggle.Checked+=delegate{PreviewLook();};
        darkToggle.Unchecked+=delegate{PreviewLook();};
        sizeSlider=Get<Slider>("SizeSlider");fadeSlider=Get<Slider>("FadeSlider");
        sizeSlider.ValueChanged+=delegate{PreviewLook();};
        fadeSlider.ValueChanged+=delegate{PreviewLook();};
        On("Appearance",ShowLook);
        On("ApplyLook",delegate{FinishLook(true);});
        On("BackLook",delegate{FinishLook(false);});
        On("ResetLook",delegate{darkToggle.IsChecked=false;iconSlider.Value=100;sizeSlider.Value=100;fadeSlider.Value=0;});
        On("Ask",delegate{
            if(busy!=null){Cancel();FocusChat();}
            else ExpandAsk();
        });
        panel.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
            if(e.Key==Key.Escape){
                if(page==3)FinishLook(false);
                else if(expanded){Tuck();FocusChat();}
                else Collapse();
                e.Handled=true;
            }
            else if(page==0 && !expanded && busy==null && Keyboard.Modifiers==ModifierKeys.Control && e.Key==Key.V){
                e.Handled=true;ExpandAsk();input.Paste();
            }
        };
        // Only routed text events inside our own focused chat can open the box.
        panel.PreviewTextInput+=delegate(object sender,TextCompositionEventArgs e){
            if(page!=0 || expanded || busy!=null || String.IsNullOrEmpty(e.Text) ||
               char.IsControl(e.Text[0]) || !panel.IsKeyboardFocusWithin)return;
            if(TypeIntoAsk(e.Text))e.Handled=true;
        };
        panel.Deactivated+=delegate{if(page==0)Tuck();};
        panel.AddHandler(Mouse.PreviewMouseUpEvent,new MouseButtonEventHandler(delegate(object s,MouseButtonEventArgs e){
            if(page!=0 || !expanded || Get<Border>("Composer").IsMouseOver || input.IsMouseCaptured)return;
            panel.Dispatcher.BeginInvoke(new Action(delegate{if(page==0 && expanded && !input.IsMouseCaptured)Tuck();}));
        }),true);
        UpdateAsk();ApplyLook();
    }
    void ShowLook(){
        if(connecting!=null || page!=1)return;
        RememberCentre();previewing=true;
        changingLook=true;
        iconSlider.Value=prefs.IconSize.Value;darkToggle.IsChecked=prefs.DarkMode;sizeSlider.Value=prefs.UiSize;fadeSlider.Value=prefs.Transparency;
        changingLook=false;
        Text("LookNote").Text="The icon and preview update as you drag.";
        Page(3);Text("Heading").Text="Appearance";PreviewLook();
        if(!testing)sizeSlider.Focus();
    }
    void PreviewLook(){
        if(changingLook || page!=3)return;
        Theme(darkToggle.IsChecked==true);
        Get<Border>("Bubble").Background=Get<System.Windows.Shapes.Path>("Tail").Fill=Backdrop(0);
        Text("IconValue").Text=iconSlider.Value.ToString("0")+"%";
        Text("SizeValue").Text=sizeSlider.Value.ToString("0")+"%";
        Text("FadeValue").Text=fadeSlider.Value.ToString("0")+"%";
        double z=sizeSlider.Value/100;
        var sample=Get<Border>("Sample");
        sample.LayoutTransform=new ScaleTransform(z,z);
        sample.Background=Backdrop(fadeSlider.Value);
        // The editor stays fixed while dragging, even when the icon is near an edge.
        ResizeOrb(iconSlider.Value/100);
    }
    void FinishLook(bool save){
        if(save){
            int? oldIcon=prefs.IconSize;bool oldDark=prefs.DarkMode;
            prefs.IconSize=(int)iconSlider.Value;prefs.DarkMode=darkToggle.IsChecked==true;
            int oldSize=prefs.UiSize,oldFade=prefs.Transparency;
            int? oldX=prefs.X,oldY=prefs.Y;
            prefs.X=(int)Math.Round(orb.Left*dpi);prefs.Y=(int)Math.Round(orb.Top*dpi);
            prefs.UiSize=(int)sizeSlider.Value;prefs.Transparency=(int)fadeSlider.Value;
            try{if(!testing)prefs.Save(prefs.ProtectedKey!=null);}
            catch{
                prefs.IconSize=oldIcon;prefs.DarkMode=oldDark;prefs.UiSize=oldSize;prefs.Transparency=oldFade;
                prefs.X=oldX;prefs.Y=oldY;
                Text("LookNote").Text="Couldn’t save appearance on this PC. Please try again.";return;
            }
        }
        Page(1);Text("Heading").Text="Settings   ·   v1.2.1";
        if(!testing)Btn("Appearance").Focus();
    }
    void ResizeOrb(double scale){
        var area=CurrentArea();
        if(!previewing)RememberCentre();
        double x=centreX,y=centreY;
        
        if(Math.Abs(orbScale-scale)<.001)return;
        orbScale=scale;
        orb.Width=orb.Height=86*scale;
        var content=(Grid)orb.Content;
        content.Width=content.Height=86;
        content.LayoutTransform=new ScaleTransform(scale,scale);
        if(!(testing && placing) && !double.IsNaN(x) && !double.IsNaN(y)){
            orb.Left=Clamp(x-orb.Width/2,area.Left/dpi,area.Right/dpi-orb.Width);
            orb.Top=Clamp(y-orb.Height/2,area.Top/dpi,area.Bottom/dpi-orb.Height);
        }
    }
    void ApplyLook(){
        bool editor=page==3;
        double s=prefs.UiSize/100.0;
        var area=CurrentArea();
        layoutArea=area;layoutDpi=dpi;
        double height=area.Height/dpi,width=area.Width/dpi;
        double safe=Math.Min(width/408,height/(page==1?455:page==3?560:510));
        // Keep the settings controls legible enough to reverse extreme choices.
        double z=Math.Min(editor?1:s,safe);
        if(!editor){ResizeOrb(prefs.IconSize.Value/100.0);previewing=false;}
        panel.BeginAnimation(Window.OpacityProperty,null);
        Theme(editor?darkToggle.IsChecked==true:prefs.DarkMode);
        Brush background=Backdrop(page==0?prefs.Transparency:0);
        Get<Border>("Bubble").Background=background;
        Get<System.Windows.Shapes.Path>("Tail").Fill=background;
        Get<Border>("Composer").Background=background;
        panel.Width=408*z;
        Get<Grid>("Surface").LayoutTransform=new ScaleTransform(z,z);
        Get<ScrollViewer>("ConfigBody").MaxHeight=Clamp(height/z-242,175,385);
        answer.MaxHeight=Clamp(height/z-334,78,224);
        See("Appearance",page==1);
        if(panel.IsVisible)panel.UpdateLayout();
        Place();
    }
    void FocusChat(){
        if(page!=0)return;
        if(expanded)input.Focus();else Btn("Ask").Focus();
    }
    void UpdateAsk(){
        bool stop=busy!=null;
        Text("AskLabel").Text=stop?"Stop":input.Text.Length==0?"Ask…":"Draft";
        Btn("Ask").ToolTip=stop?"Cancel reply":input.Text.Length==0?"Click or type to ask":"Resume your draft";
        System.Windows.Automation.AutomationProperties.SetName(Btn("Ask"),stop?"Cancel reply":"Ask Assistling");
        See("Pencil",!stop);See("Ask",!expanded);
        See("Actions",!expanded || Get<WrapPanel>("Quick").Visibility==Visibility.Visible);
    }
    void Tuck(){
        if(!expanded)return;
        expanded=false;See("Composer",false);UpdateAsk();Place();
    }
    void ExpandAsk(){
        if(page!=0 || busy!=null)return;
        Keep();
        if(!expanded){
            expanded=true;UpdateAsk();See("Composer",true);
            var bar=Get<Border>("Composer");
            if(!testing){
                var duration=TimeSpan.FromMilliseconds(130);
                bar.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.1,1,duration){FillBehavior=FillBehavior.Stop});
                ((TranslateTransform)bar.RenderTransform).BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(-6,0,duration){FillBehavior=FillBehavior.Stop});
            }
            panel.UpdateLayout();Place();
        }
        if(!testing)panel.Activate();
        input.Focus();input.CaretIndex=input.Text.Length;
    }
    bool TypeIntoAsk(string characters){
        if(page!=0 || expanded || busy!=null || String.IsNullOrEmpty(characters))return false;
        ExpandAsk();
        int room=input.MaxLength-input.Text.Length;
        if(room>=characters.Length)input.AppendText(characters);
        input.CaretIndex=input.Text.Length;
        return true;
    }
 }
}

