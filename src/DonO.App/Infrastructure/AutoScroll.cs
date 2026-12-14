// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;

namespace DonO.App.Infrastructure;

/// <summary>Keeps the newest line of a list in view, like a console.</summary>
public static class AutoScroll
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled", typeof(bool), typeof(AutoScroll), new PropertyMetadata(false, OnChanged));

    public static bool GetEnabled(DependencyObject element) => (bool)element.GetValue(EnabledProperty);

    public static void SetEnabled(DependencyObject element, bool value) => element.SetValue(EnabledProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ListBox list && e.NewValue is true && list.Items is INotifyCollectionChanged items)
        {
            items.CollectionChanged += (_, change) =>
            {
                if (change.Action == NotifyCollectionChangedAction.Add && list.Items.Count > 0)
                {
                    list.ScrollIntoView(list.Items[^1]);
                }
            };
        }
    }
}
