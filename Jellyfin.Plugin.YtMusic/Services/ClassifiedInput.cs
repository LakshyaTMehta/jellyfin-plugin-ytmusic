namespace Jellyfin.Plugin.YtMusic.Services;

/// <summary>
/// The classified search box input.
/// </summary>
/// <param name="Kind">What the input refers to.</param>
/// <param name="Value">The search text, video id or playlist id.</param>
public readonly record struct ClassifiedInput(InputKind Kind, string Value);
