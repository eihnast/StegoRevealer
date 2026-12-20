using System;
using System.Threading.Tasks;
using Avalonia.Styling;
using Tmds.DBus.Protocol;

namespace StegoRevealer.UI.Tools;

public static class LinuxTheme
{
    // Настройка color-scheme из XDG Desktop Portal: 0 - нет предпочтений, 1 - тёмная, 2 - светлая
    public static async Task<ThemeVariant> GetSystemTheme()
    {
        uint colorScheme;
        try
        {
            colorScheme = await ReadColorScheme("ReadOne");
        }
        catch (DBusErrorReplyException ex) when (ex.ErrorName == "org.freedesktop.DBus.Error.UnknownMethod")
        {
            // В старых версиях есть только Read, возвращающий значение в двух вложенных variant
            colorScheme = await ReadColorScheme("Read");
        }

        return colorScheme == 2 ? ThemeVariant.Light : ThemeVariant.Dark;
    }

    private static Task<uint> ReadColorScheme(string method)
    {
        var connection = DBusConnection.Session;
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(
            destination: "org.freedesktop.portal.Desktop",
            path: "/org/freedesktop/portal/desktop",
            @interface: "org.freedesktop.portal.Settings",
            member: method,
            signature: "ss");
        writer.WriteString("org.freedesktop.appearance");
        writer.WriteString("color-scheme");

        return connection.CallMethodAsync(writer.CreateMessage(), (message, _) =>
        {
            var value = message.GetBodyReader().ReadVariantValue();
            if (method == "Read")
                value = value.GetVariantValue();

            return value.GetUInt32();
        }).WaitAsync(TimeSpan.FromSeconds(2));
    }
}
