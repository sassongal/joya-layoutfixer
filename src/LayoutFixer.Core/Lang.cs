namespace LayoutFixer.Core;

public enum Lang { En, He }

public static class LangExtensions
{
    public static Lang Other(this Lang lang) => lang == Lang.En ? Lang.He : Lang.En;
}
