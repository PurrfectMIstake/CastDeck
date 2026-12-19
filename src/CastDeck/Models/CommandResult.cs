namespace CastDeck.Models;

/// <summary>Outcome of an action sent to a TV or ADB endpoint.</summary>
public sealed record CommandResult(bool Success, string Message, string Output = "")
{
    public static CommandResult Ok(string message = "", string output = "") => new(true, message, output);

    public static CommandResult Fail(string message, string output = "") => new(false, message, output);
}
