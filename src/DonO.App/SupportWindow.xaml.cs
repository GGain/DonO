// SPDX-License-Identifier: GPL-3.0-or-later
using System.Windows;
using System.Windows.Media.Imaging;

namespace DonO.App;

public partial class SupportWindow : Window
{
    public SupportWindow()
    {
        InitializeComponent();
        BankCode.Source = new BitmapImage(new Uri("pack://application:,,,/DonO;component/Assets/donate-qr.png"));
    }
}
