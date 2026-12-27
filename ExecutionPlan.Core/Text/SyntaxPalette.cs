using System;

namespace ExecutionPlan.Core.Text
{
    // One colour (0xRRGGBB) per TokenKind; the default is the SSMS / Visual Studio light theme
    public sealed class SyntaxPalette
    {
        private readonly int[] _rgb;

        // One 0xRRGGBB value per TokenKind, in enum order
        public SyntaxPalette(int[] rgb)
        {
            if (rgb == null || rgb.Length != Enum.GetValues(typeof(TokenKind)).Length) throw new ArgumentException("one colour per TokenKind", nameof(rgb));
            _rgb = (int[])rgb.Clone();
        }

        // The 0xRRGGBB colour of a kind
        public int this[TokenKind kind] => _rgb[(int)kind];
        public int Count => _rgb.Length;
        public static int Red(int rgb) => (rgb >> 16) & 0xFF;
        public static int Green(int rgb) => (rgb >> 8) & 0xFF;
        public static int Blue(int rgb) => rgb & 0xFF;

        // SSMS / Visual Studio light, the theme's colours (Theme.Syntax*) in TokenKind order
        public static readonly SyntaxPalette SsmsLight = new SyntaxPalette(new[]
        {
            Theme.SyntaxDefault.Rgb, Theme.SyntaxKeyword.Rgb, Theme.SyntaxString.Rgb, Theme.SyntaxComment.Rgb, Theme.SyntaxNumber.Rgb,
            Theme.SyntaxFunction.Rgb, Theme.SyntaxOperator.Rgb, Theme.SyntaxVariable.Rgb, Theme.SyntaxIdentifier.Rgb,
            Theme.SyntaxXmlTag.Rgb, Theme.SyntaxXmlDelimiter.Rgb, Theme.SyntaxXmlAttributeName.Rgb, Theme.SyntaxXmlAttributeValue.Rgb
        });
    }
}
