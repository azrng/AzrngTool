using Avalonia.Data.Converters;
using System;
using System.Globalization;

namespace AzrngTools.Converters;

/// <summary>
/// 取字符串首字符作为展示字章（首页启动台工具卡片图章用）；空值返回空字符串
/// </summary>
public class FirstCharConverter : IValueConverter
{
    /// <summary>
    /// 转换值
    /// </summary>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is string text && text.Length > 0
            ? text[..1]
            : string.Empty;
    }

    /// <summary>
    /// 反向转换值
    /// </summary>
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
