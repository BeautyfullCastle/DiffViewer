using System.Globalization;
using System.Windows.Data;

namespace DiffViewer.Views;

internal sealed class SelectedMethodConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values.Length == 2 && values[0] is Services.IDiffModeProvider method && ReferenceEquals(method, values[1]);

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
