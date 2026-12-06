using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.IO.Path;
using PatchdEQManager.Models;
using PatchdEQManager.Services;
using Microsoft.Win32;
using System.Text.Json.Nodes;
using System.Text.Json;

namespace PatchdEQManager;
public partial class MainWindow
{
    private readonly List<TextBox> fields = new();
    private readonly List<Slider> sliders = new();
    private static readonly string[] Colors = ["#F24B52","#FFA71A","#AFE644","#35C8BC","#D745E4","#40DDA0","#22CFE6","#60A9F2","#A362E5","#EE4E98"];
    private static Brush BrushOf(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
    private Brush BandColor(int i) => BrushOf(Colors[i%Colors.Length]);
    private void SetupEditor()
    {
        ViewModel.Filters.CollectionChanged += (_,_)=>BuildCards();
        ViewModel.PropertyChanged += (_,e)=>{ if(e.PropertyName==nameof(ViewModel.PreampDb)) DrawResponse(); };
        PreviewKeyDown += EditorTab;
        BuildCards();
    }
    private void EditorTab(object sender, KeyEventArgs e)
    {
        if(e.Key!=Key.Tab || (Keyboard.Modifiers & ModifierKeys.Control)!=0) return;
        int delta=(Keyboard.Modifiers & ModifierKeys.Shift)!=0?-1:1;
        if(Keyboard.FocusedElement is TextBox box && fields.Contains(box))
        {
            int n=(fields.IndexOf(box)+delta+fields.Count)%fields.Count;
            fields[n].Focus(); fields[n].SelectAll(); fields[n].BringIntoView(); e.Handled=true;
        }
        else if(Keyboard.FocusedElement is Slider slider && sliders.Contains(slider))
        {
            int n=(sliders.IndexOf(slider)+delta+sliders.Count)%sliders.Count;
            sliders[n].Focus(); sliders[n].BringIntoView(); e.Handled=true;
        }
    }
    private void BuildCards()
    {
        if(BandPanel is null || DataContext is null) return;
        fields.Clear(); sliders.Clear(); BandPanel.Children.Clear(); int i=0;
        foreach(var f in ViewModel.Filters)
        {
            var accent=BandColor(i++); var card=new Border { Width=164, Margin=new Thickness(0,0,7,3), Padding=new Thickness(7), Background=BrushOf("#141517"), BorderBrush=accent, BorderThickness=new Thickness(3,1,1,1), CornerRadius=new CornerRadius(4)};
            var stack=new StackPanel(); card.Child=stack; BandPanel.Children.Add(card);
            card.PreviewMouseDown += (_,_)=>ViewModel.SelectedFilter=f;
            var header=new DockPanel(); var del=new Button { Content="×",Padding=new Thickness(6,0,6,0),Margin=new Thickness(0),IsTabStop=false }; DockPanel.SetDock(del,Dock.Right); header.Children.Add(del); del.Click+=(_,_)=>{ViewModel.SelectedFilter=f;ViewModel.RemoveFilterCommand.Execute(null);};
            var on=new CheckBox {Content=$"BAND {i:00}",IsChecked=f.Enabled,Foreground=accent,IsTabStop=false}; header.Children.Add(on); on.Checked+=(_,_)=>{f.Enabled=true;DrawResponse();};on.Unchecked+=(_,_)=>{f.Enabled=false;DrawResponse();}; stack.Children.Add(header);
            var grid=new Grid { Margin=new Thickness(0,5,0,3) };for(int j=0;j<3;j++) grid.ColumnDefinitions.Add(new ColumnDefinition()); stack.Children.Add(grid);
            AddParameter(grid,0,"FREQ",f.FrequencyHz,20,20000,true,v=>f.FrequencyHz=v,"0.##");
            AddParameter(grid,1,"GAIN",f.GainDb,-24,24,false,v=>f.GainDb=v,"0.##");
            AddParameter(grid,2,"Q",f.Q,0.05,30,true,v=>f.Q=v,"0.###");
            var types = new List<KeyValuePair<string, string>>
            {
                new("PK", "Peaking"),
                new("LS", "Low Shelf"),
                new("HS", "High Shelf"),
                new("LP", "Low Pass"),
                new("HP", "High Pass"),
                new("NO", "Notch"),
                new("AP", "All Pass")
            };
            if (!types.Any(t => t.Key == f.Type))
                types.Add(new(f.Type, $"Unknown ({f.Type})"));
            var combo = new ComboBox
            {
                ItemsSource = types,
                DisplayMemberPath = "Value",
                SelectedValuePath = "Key",
                SelectedValue = f.Type,
                Height = 28,
                IsTabStop = false,
                Foreground = accent
            };
            combo.SelectionChanged += (_, _) =>
            {
                if (combo.SelectedValue is string type)
                {
                    f.Type = type;
                    DrawResponse();
                }
            };
            stack.Children.Add(combo);
        }
        var add=new Button {Content="+ ADD BAND",Width=110,Height=190,IsTabStop=false};add.Click+=(_,_)=>ViewModel.AddFilterCommand.Execute(null);BandPanel.Children.Add(add);DrawResponse();
    }
    private void AddParameter(Grid grid,int col,string label,double initial,double min,double max,bool log,Action<double> set,string format)
    {
        double Encode(double v)=>log?Math.Log10(v):v;
        double Decode(double v)=>log?Math.Pow(10,v):v;
        var stack=new StackPanel{Margin=new Thickness(1,0,1,0)};Grid.SetColumn(stack,col);grid.Children.Add(stack);
        stack.Children.Add(new TextBlock{Text=label,FontSize=9,HorizontalAlignment=HorizontalAlignment.Center,Foreground=BrushOf("#A2A6AC")});
        var slider=new Slider{Orientation=Orientation.Vertical,Height=116,Minimum=Encode(min),Maximum=Encode(max),Value=Encode(Math.Clamp(initial,min,max)),IsTabStop=false,Focusable=true,SmallChange=log?0.015:0.1,LargeChange=log?0.1:1,HorizontalAlignment=HorizontalAlignment.Center};
        stack.Children.Add(slider);sliders.Add(slider);
        slider.PreviewMouseDown+=(_,_)=>slider.Focus();
        var box=new TextBox{Text=initial.ToString(format,CultureInfo.InvariantCulture),Padding=new Thickness(2),FontSize=11,Margin=new Thickness(0,4,0,0),HorizontalContentAlignment=HorizontalAlignment.Center}; stack.Children.Add(box);fields.Add(box);
        bool syncing=false; double last=initial;
        bool Read(out double v)=>double.TryParse(box.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out v)&&double.IsFinite(v)&&v>=min&&v<=max;
        slider.ValueChanged+=(_,_)=>{if(syncing)return; syncing=true;last=Math.Clamp(Decode(slider.Value),min,max);last=Math.Round(last,label=="FREQ"?2:3);set(last);box.Text=last.ToString(format,CultureInfo.InvariantCulture);syncing=false;DrawResponse();};
        box.TextChanged+=(_,_)=>{if(syncing||!Read(out var v))return;syncing=true;last=v;set(v);slider.Value=Encode(v);syncing=false;DrawResponse();};
        void Commit(){if(syncing)return;syncing=true;box.Text=last.ToString(format,CultureInfo.InvariantCulture);syncing=false;}
        box.LostKeyboardFocus+=(_,_)=>Commit();
        box.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter){Commit();e.Handled=true;}else if(e.Key==Key.Up||e.Key==Key.Down){var step=label=="FREQ"?1:label=="GAIN"?0.1:0.05;box.Text=Math.Clamp(last+(e.Key==Key.Up?step:-step),min,max).ToString(format,CultureInfo.InvariantCulture);e.Handled=true;}};
    }
    private void ResponseCanvas_SizeChanged(object sender, SizeChangedEventArgs e)=>DrawResponse();
    private void DrawResponse()
    {
        if(ResponseCanvas is null||DataContext is null)return;var canvas=ResponseCanvas;canvas.Children.Clear();double w=canvas.ActualWidth,h=canvas.ActualHeight;if(w<80||h<60)return;
        double left=42,top=23,right=w-12,bottom=h-25;double X(double f)=>left+Math.Log10(f/20)/3*(right-left);
        double peak=0;for(int i=0;i<=220;i++)peak=Math.Max(peak,Math.Abs(FrequencyResponse.At(ViewModel.Filters,20*Math.Pow(1000,i/220.0))));double limit=double.IsFinite(peak)?Math.Clamp(Math.Ceiling(peak/6)*6,12,60):60;
        double Y(double db)=>top+(limit-Math.Clamp(db,-limit,limit))/(2*limit)*(bottom-top);
        void Line(double x1,double y1,double x2,double y2,string color){canvas.Children.Add(new Line{X1=x1,Y1=y1,X2=x2,Y2=y2,Stroke=BrushOf(color),StrokeThickness=1});}
        void Text(string text,double x,double y){var t=new TextBlock{Text=text,FontSize=10,Foreground=BrushOf("#93989E")};Canvas.SetLeft(t,x);Canvas.SetTop(t,y);canvas.Children.Add(t);}
        Text("EQ RESPONSE  ·  48 kHz estimate  ·  preamp excluded",left,2);
        for(double d=-limit;d<=limit;d+=limit/3){var y=Y(d);Line(left,y,right,y,Math.Abs(d)<0.01?"#60666A":"#27292C");Text(d.ToString("+0;-0;0"),3,y-6);}
        foreach(double f in new double[]{20,50,100,200,500,1000,2000,5000,10000,20000}){var x=X(f);Line(x,top,x,bottom,"#27292C");Text(f>=1000?$"{f/1000:0}k":$"{f:0}",x-8,bottom+5);}
        var curve=new Polyline{Stroke=BrushOf("#E0E4E6"),StrokeThickness=2};for(int i=0;i<=400;i++){double f=20*Math.Pow(1000,i/400.0);double db=FrequencyResponse.At(ViewModel.Filters,f);if(double.IsFinite(db))curve.Points.Add(new Point(X(f),Y(db)));}canvas.Children.Add(curve);
        int n=0;foreach(var f in ViewModel.Filters){var brush=BandColor(n++);if(!f.Enabled||f.FrequencyHz<20||f.FrequencyHz>20000||!double.IsFinite(f.GainDb))continue;var dot=new Ellipse{Width=8,Height=8,Fill=brush};Canvas.SetLeft(dot,X(f.FrequencyHz)-4);Canvas.SetTop(dot,Y(f.GainDb)-4);canvas.Children.Add(dot);}
    }
    private void LabelTest_Click(object sender,RoutedEventArgs e)
    {
        if (ExperimentalLabels.IsChecked != true || ViewModel.SelectedChannel is null || ViewModel.SourceNode?.Id is not int id) return;
        if (MessageBox.Show("Test the unverified title field? Patchd will restart and may be terminated after backup. Restore the original configuration if necessary.", "Experimental label", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        try
        {
            var path = ViewModel.StorePath; var index = ViewModel.SelectedChannel.Index; var label = ViewModel.PresetName;
            var backup = PatchdRestartService.Apply(path, index, id, () => {
                var original = PatchdRestartService.Backup(path, "label-original");
                var root = JsonNode.Parse(File.ReadAllText(original))!.AsObject();
                var mixer = root["mixer"]!.AsObject(); var snap = JsonNode.Parse(mixer["snapshot"]!.GetValue<string>())!.AsObject();
                var eq = PatchdStoreService.GetInput(snap, index)["dspRack"]!.AsArray().OfType<JsonObject>().Single(n => n["nodeType"]?.GetValue<int>() == 3 && n["id"]?.GetValue<int>() == id);
                eq["title"] = label; mixer["snapshot"] = snap.ToJsonString();
                var test = System.IO.Path.Combine(PatchdRestartService.BackupFolder, "label-test-" + Guid.NewGuid().ToString("N") + ".json");
                File.WriteAllText(test, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
                PatchdRestartService.ReplaceFromFile(path, test);
                return original;
            });
            ViewModel.Status = "Label test applied. Original: " + backup + ". Display support is unverified.";
        } catch (Exception ex) { MessageBox.Show(ex.Message, "Label test", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
    private void ExportOriginal_Click(object sender, RoutedEventArgs e)
    {
        try { ViewModel.Status = "Current on-disk configuration exported: " + PatchdRestartService.Backup(ViewModel.StorePath, "manual-original"); }
        catch (Exception ex) { ViewModel.Status = ex.Message; }
    }
    private void RestoreOriginal_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(PatchdRestartService.BackupFolder);
        var dialog = new OpenFileDialog { InitialDirectory = PatchdRestartService.BackupFolder, Filter = "Recovery JSON (*.json)|*.json", Title = "Choose original configuration to restore" };
        if (dialog.ShowDialog() != true) return;
        if (MessageBox.Show("Restore the entire chosen mixer configuration? Later changes will be replaced. Patchd will restart; current configuration will be backed up.", "Restore configuration", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        try {
            var path = ViewModel.StorePath;
            if (string.Equals(System.IO.Path.GetFullPath(path), System.IO.Path.GetFullPath(dialog.FileName), StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Choose a separate recovery file.");
            var backup = PatchdRestartService.Execute(path, () => { var original = PatchdRestartService.Backup(path, "before-restore"); PatchdRestartService.ReplaceFromFile(path, dialog.FileName); return original; });
            ViewModel.RefreshChannels(); ViewModel.Status = "Restored configuration. Previous configuration: " + backup;
        } catch (Exception ex) { ViewModel.Status = "Restore failed: " + ex.Message; }
    }
}
