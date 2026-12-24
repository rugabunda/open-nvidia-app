using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace OpenNvidia.App.Views;

/// <summary>
/// Custom pinned Open NVIDIA App update card with an expandable, scrollable
/// release-changelog panel. Stays on screen until dismissed.
/// </summary>
public partial class AppUpdateNotificationWindow : Window
{
    private readonly string? _releaseUrl;
    private bool _changelogExpanded;

    public AppUpdateNotificationWindow(string title, string message, string metaText, string? releaseUrl, string changelog)
    {
        InitializeComponent();
        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;
        MetaText.Text = metaText;
        MetaBadge.Visibility = string.IsNullOrWhiteSpace(metaText) ? Visibility.Collapsed : Visibility.Visible;
        _releaseUrl = releaseUrl;
        DownloadButton.IsEnabled = !string.IsNullOrWhiteSpace(releaseUrl);
        RenderChangelog(changelog);
        Opacity = 0;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        MaxHeight = Math.Max(240, SystemParameters.WorkArea.Height - 24);
        PositionBottomRight();
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
    }

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (IsLoaded)
            PositionBottomRight();
    }

    private void PositionBottomRight()
    {
        Rect area = SystemParameters.WorkArea;
        Left = area.Right - ActualWidth - 8;
        Top = area.Bottom - ActualHeight - 8;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;
        e.Handled = true;
        Close();
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void ChangelogToggle_Click(object sender, RoutedEventArgs e)
    {
        _changelogExpanded = !_changelogExpanded;
        ChangelogPanel.Visibility = _changelogExpanded ? Visibility.Visible : Visibility.Collapsed;
        ChangelogToggleButton.Content = _changelogExpanded ? "Hide changelog" : "Show changelog";
        if (_changelogExpanded)
            ChangelogScroll.ScrollToTop();
    }

    private void Dismiss_Click(object sender, RoutedEventArgs e) => Close();

    private void Download_Click(object sender, RoutedEventArgs e)
    {
        OpenUrl(_releaseUrl);
        Close();
    }

    private static void OpenUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return;
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // Opening the browser is best-effort.
        }
    }

    private void RenderChangelog(string? markdown)
    {
        ChangelogText.Inlines.Clear();
        string text = string.IsNullOrWhiteSpace(markdown)
            ? "No release notes were published for this version."
            : markdown.Replace("\r\n", "\n").Replace('\r', '\n').Trim();

        bool first = true;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.TrimEnd();
            string trimmed = line.Trim();
            if (trimmed.Length == 0)
            {
                if (!first)
                    ChangelogText.Inlines.Add(new LineBreak());
                continue;
            }

            if (!first)
                ChangelogText.Inlines.Add(new LineBreak());
            first = false;

            if (trimmed.StartsWith('#'))
            {
                int level = 0;
                while (level < trimmed.Length && trimmed[level] == '#')
                    level++;
                string heading = trimmed[level..].Trim();
                if (heading.Length > 0)
                {
                    ChangelogText.Inlines.Add(new Run(heading)
                    {
                        FontWeight = FontWeights.Bold,
                        FontSize = level <= 2 ? 13 : 12,
                    });
                }
                continue;
            }

            if (trimmed.StartsWith("- ", StringComparison.Ordinal) || trimmed.StartsWith("* ", StringComparison.Ordinal))
            {
                string item = trimmed[2..].Trim();
                if (item.StartsWith("[ ] ", StringComparison.Ordinal))
                {
                    ChangelogText.Inlines.Add(new Run("☐ "));
                    item = item[4..];
                }
                else if (item.StartsWith("[x] ", StringComparison.OrdinalIgnoreCase))
                {
                    ChangelogText.Inlines.Add(new Run("☑ "));
                    item = item[4..];
                }
                else
                {
                    ChangelogText.Inlines.Add(new Run("• "));
                }
                AddInlineRuns(StripLinks(item));
                continue;
            }

            AddInlineRuns(StripLinks(trimmed));
        }
    }

    private static string StripLinks(string text)
        => Regex.Replace(text, @"\[([^\]]+)\]\([^)]*\)", "$1");

    private void AddInlineRuns(string text)
    {
        var plain = new StringBuilder();
        void Flush()
        {
            if (plain.Length == 0)
                return;
            ChangelogText.Inlines.Add(new Run(plain.ToString()));
            plain.Clear();
        }

        int i = 0;
        while (i < text.Length)
        {
            if (text[i] == '*' && i + 1 < text.Length && text[i + 1] == '*')
            {
                int end = text.IndexOf("**", i + 2, StringComparison.Ordinal);
                if (end > i + 2)
                {
                    Flush();
                    ChangelogText.Inlines.Add(new Run(text[(i + 2)..end]) { FontWeight = FontWeights.SemiBold });
                    i = end + 2;
                    continue;
                }
            }
            if (text[i] == '`')
            {
                int end = text.IndexOf('`', i + 1);
                if (end > i + 1)
                {
                    Flush();
                    ChangelogText.Inlines.Add(new Run(text[(i + 1)..end])
                    {
                        FontFamily = new FontFamily("Consolas"),
                        FontSize = 11,
                    });
                    i = end + 1;
                    continue;
                }
            }
            plain.Append(text[i]);
            i++;
        }
        Flush();
    }
}
