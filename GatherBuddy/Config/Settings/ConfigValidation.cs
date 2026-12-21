using System;
using System.Collections;
using System.Numerics;

namespace GatherBuddy.Config.Settings;

public static class ConfigValidation
{
    public static object? Validate(ConfigSetting setting, object? value, out bool valid)
    {
        valid = true;
        var type = Nullable.GetUnderlyingType(setting.ValueType) ?? setting.ValueType;
        if (value == null)
        {
            if (setting.AllowsNull)
            {
                return null;
            }

            if (typeof(IEnumerable).IsAssignableFrom(type) && type != typeof(string) && type.GetConstructor(Type.EmptyTypes) != null)
            {
                return Activator.CreateInstance(type);
            }

            valid = false;
            return setting.CreateDefault();
        }

        if (!type.IsInstanceOfType(value))
        {
            valid = false;
            return setting.CreateDefault();
        }

        switch (value)
        {
            case float f when !float.IsFinite(f):
            case double d when !double.IsFinite(d):
            valid = false;
            return setting.CreateDefault();
            case string s when setting.Display?.EmptyMeansDefault == true && string.IsNullOrWhiteSpace(s):
            return setting.CreateDefault();
            case Enum e when !IsDefined(type, e):
            valid = false;
            return setting.CreateDefault();
            case Vector4 v when setting.Display?.AllowTransparency != true:
            return v with { W = 1f };
        }

        if (setting.Range is { } range && IsNumeric(type))
        {
            var number = Math.Clamp(Convert.ToDouble(value), range.Min, range.Max);
            var floating = type == typeof(float) || type == typeof(double);
            if (floating && range.Step > 0)
            {
                number = Math.Round(number, StepDecimals(range.Step));
            }

            return Convert.ChangeType(floating ? number : Math.Round(number), type);
        }

        return value;
    }

    private static bool IsDefined(Type type, Enum value)
    {
        if (!type.IsDefined(typeof(FlagsAttribute), false))
        {
            return Enum.IsDefined(type, value);
        }

        ulong mask = 0;
        foreach (var defined in Enum.GetValues(type))
        {
            mask |= Bits(defined);
        }

        return (Bits(value) & ~mask) == 0;
    }

    private static ulong Bits(object value)
        => Type.GetTypeCode(Enum.GetUnderlyingType(value.GetType())) is TypeCode.Byte or TypeCode.UInt16 or TypeCode.UInt32 or TypeCode.UInt64
            ? Convert.ToUInt64(value)
            : unchecked((ulong)Convert.ToInt64(value));

    private static int StepDecimals(double step)
    {
        var decimals = 0;
        while (decimals < 6 && Math.Abs(step - Math.Round(step, decimals)) > 1e-9)
        {
            ++decimals;
        }

        return decimals;
    }

    private static bool IsNumeric(Type type)
        => type == typeof(int) || type == typeof(uint) || type == typeof(short) || type == typeof(ushort) || type == typeof(byte)
         || type == typeof(sbyte) || type == typeof(long) || type == typeof(ulong) || type == typeof(float) || type == typeof(double);
}
