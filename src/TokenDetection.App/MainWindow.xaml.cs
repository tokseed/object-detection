using System.Windows;

namespace TokenDetection.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        var model = new MainViewModel(this);
        DataContext = model;
        Closed += (_, _) => model.AnalyzeCancelCommand.Execute(null);
    }
}
