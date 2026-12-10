using System.Windows;

namespace GameLauncher;

public partial class RenameWindow : Window
{
    public string NewName { get; private set; } = "";

    public RenameWindow(string current)
    {
        InitializeComponent();
        NameBox.Text = current;
        Loaded += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (name.Length == 0) return; // пустое название не сохраняем

        NewName = name;
        DialogResult = true;
    }
}
