using System;
using System.ComponentModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Microsoft.Win32;

namespace Listok;

public partial class MainWindow : Window
{
    private const string FilterPro = "Документ RTF (*.rtf)|*.rtf|Текст UTF-8 (*.txt)|*.txt";
    private const string FilterFree = "Текст UTF-8 (*.txt)|*.txt";
    private string? path;
    private bool ready, dirty, syncing, isPro;

    public MainWindow()
    {
        InitializeComponent();
        SizeBox.ItemsSource = new[] { 8, 9, 10, 11, 12, 14, 16, 18, 20, 24, 28, 32, 36, 48, 72 };
        ready = true;
        ApplyLicenseState();
        Reset(new FlowDocument(), null);
    }

    // Включает или ограничивает Pro-функции (форматирование текста и сохранение в RTF)
    private void ApplyLicenseState()
    {
        isPro = LicenseService.IsProActive();
        SizeBox.IsEnabled = isPro;
        Bold.IsEnabled = isPro;
        Italic.IsEnabled = isPro;
        Underline.IsEnabled = isPro;
        AlignLeftBtn.IsEnabled = isPro;
        AlignCenterBtn.IsEnabled = isPro;
        AlignRightBtn.IsEnabled = isPro;
        ActivateBtn.Content = isPro ? "Pro активна" : "Активировать Pro";
        ActivateBtn.IsEnabled = !isPro;
        LicenseState.Text = isPro ? "Версия: Pro" : "Бесплатная версия (форматирование и RTF — в Pro)";
        RefreshStatus();
    }

    private async void ActivatePro(object sender, RoutedEventArgs e)
    {
        // Простое окно ввода ключа активации
        var dialog = new Window
        {
            Title = "Активация лицензии Pro",
            Width = 380,
            Height = 200,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Owner = this
        };

        var panel = new StackPanel { Margin = new Thickness(16) };
        var keyBox = new TextBox { Margin = new Thickness(0, 4, 0, 8) };
        var urlBox = new TextBox { Text = "http://localhost:5055", Margin = new Thickness(0, 4, 0, 12) };
        var okBtn = new Button { Content = "Активировать", Height = 28 };

        okBtn.Click += (_, _) => dialog.DialogResult = true;
        panel.Children.Add(new TextBlock { Text = "Ключ продукта (формат XXXX-XXXX-XXXX):" });
        panel.Children.Add(keyBox);
        panel.Children.Add(new TextBlock { Text = "Адрес сервера активации:" });
        panel.Children.Add(urlBox);
        panel.Children.Add(okBtn);
        dialog.Content = panel;

        if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(keyBox.Text))
            return;

        var (ok, message) = await LicenseService.ActivateAsync(keyBox.Text, urlBox.Text);
        MessageBox.Show(this, message, "Активация", MessageBoxButton.OK,
            ok ? MessageBoxImage.Information : MessageBoxImage.Warning);

        if (ok) ApplyLicenseState();
    }

    private static TextRange Contents(FlowDocument doc) => new(doc.ContentStart, doc.ContentEnd);
    private static bool IsText(string file) => Path.GetExtension(file).Equals(".txt", StringComparison.OrdinalIgnoreCase);
    private static string PlainText(FlowDocument doc)
    {
        string text = Contents(doc).Text;
        return text.EndsWith("\r\n", StringComparison.Ordinal) ? text[..^2] : text;
    }

    private void Reset(FlowDocument doc, string? file)
    {
        ready = false;
        Editor.Document = doc;
        path = file;
        dirty = false;
        ready = true;
        RefreshStatus();
        SyncFormat();
        Editor.Focus();
    }

    private void RefreshStatus()
    {
        string edition = isPro ? "Листок Pro" : "Листок (Free)";
        Title = (dirty ? "* " : "") + (Path.GetFileName(path) ?? "Новый документ") + " — " + edition;
        State.Text = dirty ? "Есть изменения" : path == null ? "Новый документ" : "Сохранено";
        Count.Text = $"Символов: {PlainText(Editor.Document).Length}";
    }

    private void Changed(object sender, TextChangedEventArgs e)
    {
        if (!ready) return;
        dirty = true;
        RefreshStatus();
        SyncFormat();
    }

    private void SelectionMoved(object sender, RoutedEventArgs e)
    {
        if (ready) SyncFormat();
    }

    private void SyncFormat()
    {
        syncing = true;
        var selection = Editor.Selection;
        Bold.IsChecked = Equals(selection.GetPropertyValue(TextElement.FontWeightProperty), FontWeights.Bold);
        Italic.IsChecked = Equals(selection.GetPropertyValue(TextElement.FontStyleProperty), FontStyles.Italic);
        Underline.IsChecked = selection.GetPropertyValue(Inline.TextDecorationsProperty) is TextDecorationCollection marks
            && System.Linq.Enumerable.Any(marks, mark => mark.Location == TextDecorationLocation.Underline);
        SizeBox.SelectedItem = selection.GetPropertyValue(TextElement.FontSizeProperty) is double size
            ? (int)Math.Round(size * 0.75) : null;
        syncing = false;
    }

    private void ChangeSize(object sender, SelectionChangedEventArgs e)
    {
        if (!ready || syncing || !isPro || SizeBox.SelectedItem is not int points) return;
        Editor.Selection.ApplyPropertyValue(TextElement.FontSizeProperty, points / 0.75);
        Editor.Focus();
    }

    private bool MayDiscard()
    {
        if (!dirty) return true;
        var answer = MessageBox.Show(this, "Сохранить изменения в документе?", "Листок",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        return answer == MessageBoxResult.No || (answer == MessageBoxResult.Yes && Save(false));
    }

    private void NewFile(object sender, ExecutedRoutedEventArgs e)
    {
        if (MayDiscard()) Reset(new FlowDocument(), null);
    }

    private void OpenFile(object sender, ExecutedRoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = FilterPro };
        if (dialog.ShowDialog(this) != true || !MayDiscard()) return;
        try
        {
            var doc = new FlowDocument();
            if (IsText(dialog.FileName))
                Contents(doc).Text = File.ReadAllText(dialog.FileName, new UTF8Encoding(false, true));
            else
            {
                using var input = File.OpenRead(dialog.FileName);
                Contents(doc).Load(input, DataFormats.Rtf);
            }
            Reset(doc, dialog.FileName);
        }
        catch (Exception ex) { ShowError("открыть", ex); }
    }

    private bool Save(bool choosePath)
    {
        string? target = path;
        if (choosePath || target == null)
        {
            var dialog = new SaveFileDialog
            {
                Filter = isPro ? FilterPro : FilterFree,
                FileName = Path.GetFileName(path) ?? "Документ",
                FilterIndex = isPro && path != null && IsText(path) ? 2 : 1,
                AddExtension = true
            };
            if (dialog.ShowDialog(this) != true) return false;
            target = dialog.FileName;
        }
        if (!isPro && !IsText(target))
        {
            MessageBox.Show(this, "Сохранение в формате RTF доступно только в Pro-версии.",
                "Ограничение бесплатной версии", MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }
        if (IsText(target) && MessageBox.Show(this, "В TXT сохранится только текст. Продолжить?",
            "Сохранение в TXT", MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK)
            return false;
        string temp = Path.Combine(Path.GetDirectoryName(target)!, Path.GetRandomFileName());
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            {
                if (IsText(target)) output.Write(Encoding.UTF8.GetBytes(PlainText(Editor.Document)));
                else Contents(Editor.Document).Save(output, DataFormats.Rtf);
            }
            File.Move(temp, target, true);
            path = target;
            dirty = false;
            RefreshStatus();
            return true;
        }
        catch (Exception ex) { ShowError("сохранить", ex); return false; }
        finally { try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }

    private void ShowError(string action, Exception ex) => MessageBox.Show(this,
        $"Не удалось {action} файл.\n{ex.Message}", "Листок", MessageBoxButton.OK, MessageBoxImage.Error);
    private void SaveFile(object sender, ExecutedRoutedEventArgs e) => Save(false);
    private void SaveAsFile(object sender, ExecutedRoutedEventArgs e) => Save(true);
    private void OnClosing(object? sender, CancelEventArgs e) => e.Cancel = !MayDiscard();
    private void Exit(object sender, RoutedEventArgs e) => Close();
}
