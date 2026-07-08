using System;

namespace Uno.Extensions.Reactive;

/// <summary>
/// Compile-only shim. The linked domain records carry [ReactiveBindable(false)] to steer
/// the MVUX generator in the app head. This test project links those sources but never runs
/// the generator, so it only needs the attribute symbol to resolve — no Reactive UI package.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
internal sealed class ReactiveBindableAttribute : Attribute
{
    public ReactiveBindableAttribute(bool isEnabled) => IsEnabled = isEnabled;

    public bool IsEnabled { get; }
}
