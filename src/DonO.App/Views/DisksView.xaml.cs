// SPDX-License-Identifier: GPL-3.0-or-later

using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DonO.App.Pages;
using DonO.Core.Disks;

namespace DonO.App.Views;

public partial class DisksView : UserControl
{
    public DisksView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is DisksPage old)
            {
                old.PropertyChanged -= OnChanged;
            }

            if (e.NewValue is DisksPage page)
            {
                page.PropertyChanged += OnChanged;
                Paint(page.Worst);
            }
        };
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DisksPage.Worst) && sender is DisksPage page)
        {
            Paint(page.Worst);
        }
    }

    /// <summary>The banner takes the colour of the worst disk; its words say the same.</summary>
    private void Paint(HealthLevel worst)
    {
        var (soft, strong) = worst switch
        {
            HealthLevel.Critical => ("CriticalSoft", "Critical"),
            HealthLevel.Warning => ("WarningSoft", "Warning"),
            _ => ("GoodSoft", "Good"),
        };
        Banner.Background = (Brush)FindResource(soft);
        VerdictText.Foreground = (Brush)FindResource(strong);
    }
}
