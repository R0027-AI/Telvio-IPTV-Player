using System.Diagnostics;
using System.IO;
using System.Windows;
using W=System.Windows.Controls;
namespace TelvioIPTV;
public partial class MainWindow
{
    private void AboutClick(object s,RoutedEventArgs e)
    {
        var stack=new W.StackPanel { Margin=new Thickness(24) };
        var dialog=new Window {Owner=this,Title=T("Дастур ҳақида"),Icon=Icon,Width=510,
            SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            ResizeMode=ResizeMode.NoResize,Background=Background,Foreground=Foreground,Content=stack};
        stack.Children.Add(new W.Image{Source=new System.Windows.Media.Imaging.BitmapImage(
            new Uri("pack://application:,,,/Assets/Logo.png")),Width=92,Height=92});
        void Label(string text,int size) => stack.Children.Add(new W.TextBlock{
            Text=text,FontSize=size,TextAlignment=TextAlignment.Center,Margin=new Thickness(4)});
        Label("Telvio IPTV Player",24);
        Label("v"+typeof(MainWindow).Assembly.GetName().Version?.ToString(3),15);
        Label(T("Ҳуқуқ эгаси")+" · © 2026 TelvioIPTV",15);
        void Link(string caption,string file)
        {
            var button=new W.Button{Content=caption,Style=(Style)FindResource(typeof(W.Button)),Background=(System.Windows.Media.Brush)Resources["TileBrush"],Foreground=Foreground};
            button.Click+=(_,_)=>{
                var path=Path.Combine(AppContext.BaseDirectory,"Licenses",file);
                try {Process.Start(new ProcessStartInfo(path){UseShellExecute=true});}
                catch {System.Windows.MessageBox.Show(dialog,path);}
            };
            stack.Children.Add(button);
        }
        Link(T("Лицензия шартлари"),"EULA-"+_lang+".txt");
        Link(T("Кутубхоналар"),"");
        dialog.SourceInitialized+=(_,_)=>SetTitleTheme(dialog,!_store.Light);
        dialog.ShowDialog();
    }
}
