/*using System.Windows.Controls;

namespace ParkWise.App.Views;

public partial class NewSimulationView : UserControl
{
    public NewSimulationView() => InitializeComponent();
}*/


using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using ParkWise.App.ViewModels;

namespace ParkWise.App.Views;

public partial class NewSimulationView : UserControl
{
    public NewSimulationView()
    {
        InitializeComponent();

        // O Document do RichTextBox não aceita Binding, por isso é atribuído aqui
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is INotifyPropertyChanged oldViewModel)
            oldViewModel.PropertyChanged -= OnViewModelPropertyChanged;

        if (e.NewValue is INotifyPropertyChanged newViewModel)
            newViewModel.PropertyChanged += OnViewModelPropertyChanged;

        RefreshAnalysis();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NewSimulationViewModel.ResultsAnalysisDocument))
            RefreshAnalysis();
    }

    private void RefreshAnalysis()
    {
        if (DataContext is NewSimulationViewModel viewModel)
            AnalysisRichTextBox.Document = viewModel.ResultsAnalysisDocument;
    }
}