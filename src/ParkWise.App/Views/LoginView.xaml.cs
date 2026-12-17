using System.Windows;
using System.Windows.Controls;
using ParkWise.App.ViewModels;

namespace ParkWise.App.Views;

public partial class LoginView : UserControl
{
    public LoginView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is LoginViewModel previous)
            previous.LoginSucceeded -= PasswordInput.Clear;

        if (e.NewValue is LoginViewModel current)
            current.LoginSucceeded += PasswordInput.Clear;
    }

    private void PasswordInput_PasswordChanged(
        object sender,
        RoutedEventArgs e)
    {
        if (DataContext is LoginViewModel viewModel)
        {
            viewModel.Password = PasswordInput.Password;
        }
    }
}
