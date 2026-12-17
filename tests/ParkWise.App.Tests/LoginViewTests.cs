using System.Windows.Controls;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ParkWise.App.ViewModels;
using ParkWise.App.Views;

namespace ParkWise.App.Tests;

[TestClass]
[DoNotParallelize]
public sealed class LoginViewTests
{
    [STATestMethod]
    public void PasswordBoxIsClearedOnlyAfterSuccessfulLogin()
    {
        var app = new App();
        try
        {
            app.InitializeComponent();
            var model = new LoginViewModel { Email = "teste@parkwise.pt" };
            var view = new LoginView { DataContext = model };
            var input = (PasswordBox)view.FindName("PasswordInput");

            input.Password = "errada";
            model.LoginCommand.Execute(null);
            Assert.AreEqual("errada", input.Password);

            input.Password = "ParkWise123!";
            model.LoginCommand.Execute(null);
            Assert.AreEqual(string.Empty, model.ErrorMessage);
            Assert.AreEqual(0, input.Password.Length);
        }
        finally
        {
            app.Shutdown();
        }
    }
}
