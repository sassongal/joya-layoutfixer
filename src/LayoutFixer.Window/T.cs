using System.Windows.Markup;
using LayoutFixer.Core;

namespace LayoutFixer.Window;

/// {l:T 'שלום', 'Hello'} in XAML.
public sealed class T(string hebrew, string english) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider services) => UiText.T(hebrew, english);
}
