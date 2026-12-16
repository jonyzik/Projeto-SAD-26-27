using System.Windows;

namespace ParkWise.App.Navigation;

public static class Dialogs
{
    public static bool Confirm(string message) =>
        MessageBox.Show(message, "ParkWise", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
        == MessageBoxResult.Yes;

    /// <summary>Abre o seletor de ficheiros para escolher um XML de parques; devolve null se o utilizador cancelar.</summary>
    public static string? PickXmlFile()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Importar parques (XML)",
            Filter = "Ficheiros XML (*.xml)|*.xml",
            CheckFileExists = true
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
