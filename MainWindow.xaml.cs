using System.Windows;
using Microsoft.Win32;
using PatchdEQManager.ViewModels;

namespace PatchdEQManager;

public partial class MainWindow : Window
{
    private MainViewModel ViewModel => (MainViewModel)DataContext;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel();
        SetupEditor();
        SourceInitialized += (_, _) => { var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle; int enabled = 1; if (DwmSetWindowAttribute(handle, 20, ref enabled, 4) != 0) DwmSetWindowAttribute(handle, 19, ref enabled, 4); int color = 0x141110; DwmSetWindowAttribute(handle, 35, ref color, 4); };
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    private void NameNode_Click(object sender, RoutedEventArgs e) { try { ViewModel.NameNode(); } catch(Exception ex) { ViewModel.Status = ex.Message; } }
    private void EditNode_Click(object sender, RoutedEventArgs e) => ViewModel.EditNode((string)((System.Windows.Controls.Button)sender).Tag);
    private void OpenStore_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select Patchd store.json",
            Filter = "Patchd store (store.json)|store.json|JSON files (*.json)|*.json|All files (*.*)|*.*",
            FileName = "store.json"
        };
        if (dialog.ShowDialog() == true)
            ViewModel.SetStorePath(dialog.FileName);
    }

    private void ImportFile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import Equalizer APO / Squiglink EQ",
            Filter = "EQ text files (*.txt)|*.txt|All files (*.*)|*.*"
        };
        if (dialog.ShowDialog() != true) return;

        try
        {
            ViewModel.ImportText(File.ReadAllText(dialog.FileName), Path.GetFileNameWithoutExtension(dialog.FileName));
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Import failed", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ImportClipboard_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!Clipboard.ContainsText())
            {
                MessageBox.Show("The clipboard does not contain text.", "Import", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            ViewModel.ImportText(Clipboard.GetText(), "Clipboard EQ");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Import failed", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export Equalizer APO text",
            Filter = "Equalizer APO text (*.txt)|*.txt",
            FileName = string.IsNullOrWhiteSpace(ViewModel.PresetName) ? "EQ-Preset.txt" : ViewModel.PresetName + ".txt"
        };
        if (dialog.ShowDialog() == true)
        {
            try { ViewModel.ExportPreset(dialog.FileName); }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Export failed", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}
