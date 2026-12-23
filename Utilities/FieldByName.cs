using System;
using System.Reflection;

namespace ScalerCore.Utilities
{
    // For asking whether a type has a field at all. AccessTools.Field answers that too, but it
    // writes a Harmony warning into the player's log for every no.
    internal static class FieldByName
    {
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        internal static FieldInfo? Find(Type type, string name)
        {
            for (Type? t = type; t != null; t = t.BaseType)
            {
                var field = t.GetField(name, Flags);
                if (field != null) return field;
            }
            return null;
        }
    }
}
