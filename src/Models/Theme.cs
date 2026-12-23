using System;
using System.Collections.Generic;
using System.Text.Json;

using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;

namespace SourceGit.Models
{
    public class Theme
    {
        public string Name { get; }
        public ThemeVariant Variant { get; }

        public static readonly List<Theme> Supported = new List<Theme>() {
            new Theme("Default", ThemeVariant.Default),
            new Theme("Dark", ThemeVariant.Dark),
            new Theme("Light", ThemeVariant.Light),
            new Theme("OLED", ThemeVariant.Dark, "OLED"),
            new Theme("Squid", ThemeVariant.Dark, "Squid"),
            new Theme("Nautilus", ThemeVariant.Dark, "Nautilus"),
            new Theme("Aurora", ThemeVariant.Dark, "Aurora"),
            new Theme("Ember", ThemeVariant.Dark, "Ember"),
            new Theme("Electric", ThemeVariant.Dark, "Electric"),
            new Theme("Retro", ThemeVariant.Dark, "Retro"),
            new Theme("Windows 95", ThemeVariant.Light, "Windows95"),
            new Theme("Tokyo Night", ThemeVariant.Dark, "TokyoNight"),
            new Theme("JetBrains Dark", ThemeVariant.Dark, "JetBrainsDark"),
            new Theme("Panda", ThemeVariant.Dark, "Panda"),
            new Theme("Catppuccin Latte", ThemeVariant.Light, "CatppuccinLatte"),
        };

        public Theme(string name, ThemeVariant variant, string colorsFile = null)
        {
            Name = name;
            Variant = variant;
            _colorsFile = colorsFile;
        }

        public static Theme Find(string name)
        {
            return Supported.Find(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? Supported[0];
        }

        /// <summary>
        ///     White text needs a contrast of at least 3:1 to be readable on the given color.
        /// </summary>
        public static bool NeedsDarkText(Color background)
        {
            static double ToLinear(byte channel)
            {
                var value = channel / 255.0;
                return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
            }

            var luminance = 0.2126 * ToLinear(background.R) + 0.7152 * ToLinear(background.G) + 0.0722 * ToLinear(background.B);
            return 1.05 / (luminance + 0.05) < 3;
        }

        public ThemeOverrides LoadColors()
        {
            if (string.IsNullOrEmpty(_colorsFile))
                return new ThemeOverrides();

            using var stream = AssetLoader.Open(new Uri($"avares://SourceGit/Resources/Themes/{_colorsFile}.json", UriKind.RelativeOrAbsolute));
            return JsonSerializer.Deserialize(stream, JsonCodeGen.Default.ThemeOverrides);
        }

        private readonly string _colorsFile;
    }
}
