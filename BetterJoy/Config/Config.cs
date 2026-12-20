using BetterJoy.Logging;
using System;
using System.Configuration;
using System.Linq;
using System.Net;
using System.Reflection;

namespace BetterJoy.Config;

public abstract class Config
{
    protected readonly ILogger? _logger;
    public bool ShowErrors = true;

    protected Config(ILogger? logger)
    {
        _logger = logger;
    }

    protected Config(Config config) : this(config._logger) { ShowErrors = config.ShowErrors; }
    public abstract void Update();
    public abstract Config Clone();

    protected virtual string? GetSettingValue(string key) => ConfigurationManager.AppSettings[key];

    private static bool TryParseValue(Type type, string value, object? current, out object? parsed)
    {
        parsed = current;

        switch (current)
        {
            case Array array:
            {
                var elementType = type.GetElementType();
                if (elementType == null)
                {
                    return false;
                }

                // Parse into a copy so a bad token never leaves a half-applied array.
                var copy = (Array)array.Clone();
                var tokens = value.Split(',', StringSplitOptions.TrimEntries);
                if (tokens.Length == 0)
                {
                    return false;
                }

                for (int i = 0; i < copy.Length; i++)
                {
                    string token = i < tokens.Length ? tokens[i] : tokens[^1];
                    object? element = copy.GetValue(i);
                    if (!TryParseValue(elementType, token, element, out object? parsedElement) ||
                        parsedElement == null)
                    {
                        return false;
                    }

                    copy.SetValue(parsedElement, i);
                }

                parsed = copy;
                return true;
            }
            case Enum:
            {
                if (Enum.TryParse(type, value, ignoreCase: true, out var enumValue) &&
                    enumValue != null &&
                    Enum.IsDefined(type, enumValue))
                {
                    parsed = enumValue;
                    return true;
                }

                return false;
            }
            case IPAddress:
            {
                if (IPAddress.TryParse(value, out var ip))
                {
                    parsed = ip;
                    return true;
                }

                return false;
            }
            case IConvertible:
            {
                try
                {
                    var converted = Convert.ChangeType(value, type);
                    if (converted != null && type.IsInstanceOfType(converted))
                    {
                        parsed = converted;
                        return true;
                    }
                }
                catch (Exception e) when (e is FormatException or InvalidCastException or OverflowException or ArgumentException)
                {
                }

                return false;
            }
            default:
            {
                var method = type.GetMethod("Parse", BindingFlags.Static | BindingFlags.Public, [typeof(string)]);
                if (method == null)
                {
                    return false;
                }

                try
                {
                    var result = method.Invoke(null, [value]);
                    if (result != null && type.IsInstanceOfType(result))
                    {
                        parsed = result;
                        return true;
                    }
                }
                catch (Exception e) when (e is TargetInvocationException or ArgumentException or InvalidCastException or FormatException or OverflowException)
                {
                }

                return false;
            }
        }
    }

    private static bool TryParseAs<T>(string value, ref T setting)
    {
        if (TryParseValue(typeof(T), value, setting, out object? parsed) && parsed is T typed)
        {
            setting = typed;
            return true;
        }

        return false;
    }

    protected void TryUpdateSetting<T>(string key, ref T setting)
    {
        var defaultValue = setting;
        var value = GetSettingValue(key);

        if (value != null)
        {
            var candidate = setting;
            if (TryParseAs(value, ref candidate))
            {
                setting = candidate;
                return;
            }
        }

        setting = defaultValue;

        if (ShowErrors)
        {
            string defaultValueTxt;
            if (defaultValue is Array array)
            {
                defaultValueTxt = $"{string.Join(",", array.Cast<object>())}";
            }
            else
            {
                defaultValueTxt = $"{defaultValue}";
            }

            _logger?.Log($"Invalid value \"{value}\" for setting {key}! Using safe value \"{defaultValueTxt}\".", LogLevel.Warning);
        }
    }
}
