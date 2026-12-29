using Stowage.Core.Age;
using Stowage.Core.Backup;

namespace Stowage.App.Localization;

/// <summary>Explains exceptions to the user.</summary>
public static class ErrorText
{
    public static string For(Exception exception) => exception switch
    {
        AgeException age => Text.Get("Error" + age.Error),
        BackupException { Path: { } path } backup => Text.Get("Error" + backup.Error) + Environment.NewLine + path,
        BackupException backup => Text.Get("Error" + backup.Error),
        _ => Text.Format("ErrorUnexpected", exception.Message),
    };

    public static string For(SourceProblem problem) => problem.Reason switch
    {
        SourceProblemReason.Link => Text.Get("ReasonLink"),
        SourceProblemReason.UnsupportedName => Text.Get("ReasonUnsupportedName"),
        _ => Text.Get("ReasonUnreadable"),
    };
}
