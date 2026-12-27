using Microsoft.UI.Xaml.Data;

namespace TimelapseMaker;

/// <summary>Lets a two-way binding connect a bool to CheckBox.IsChecked, which is a bool?.</summary>
public sealed partial class NullableBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language) => value;
    public object ConvertBack(object value, Type targetType, object parameter, string language) => value is true;
}
