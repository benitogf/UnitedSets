using System.Drawing;
using System.IO;
using Microsoft.UI.Xaml.Media.Imaging;
using UnitedSets.Configurations;
using WindowHoster;

namespace UnitedSets.Helpers;

/// <summary>
/// Loads the icons that can be chosen for tabs. See <see cref="TabAppearance.Icon"/>.
/// </summary>
static class TabIcon
{
    public static readonly string[] FileTypes = [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".ico", ".exe"];

    /// <returns>The character to show with the icon font, or an empty string if the icon is an image.</returns>
    public static string GetGlyph(string? icon)
        => icon is not null && icon.StartsWith(TabAppearance.GlyphPrefix, StringComparison.Ordinal) &&
            int.TryParse(icon.AsSpan(TabAppearance.GlyphPrefix.Length), System.Globalization.NumberStyles.HexNumber, null, out var code) &&
            code is > 0 and < 0xD800 or > 0xDFFF and <= 0xFFFF
            ? ((char)code).ToString()
            : "";

    /// <returns>Null if there is no image, or it could not be loaded.</returns>
    public static async Task<BitmapImage?> LoadImageAsync(string? icon)
    {
        if (string.IsNullOrWhiteSpace(icon) || GetGlyph(icon).Length > 0) return null;
        try
        {
            if (Path.GetExtension(icon).ToLowerInvariant() is ".exe" or ".ico")
            {
                using var bitmap = await Task.Run(() =>
                {
                    using var fileIcon = Icon.ExtractAssociatedIcon(icon);
                    return fileIcon?.ToBitmap();
                });
                return bitmap is null ? null : await bitmap.ToXAMLBitmapImageAsync();
            }
            using var content = new MemoryStream(await File.ReadAllBytesAsync(icon));
            return await content.ToXAMLBitmapImageAsync();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or COMException)
        {
            HostLog.Write("tab", $"icon could not be loaded: {e.Message}");
            return null;
        }
    }
}