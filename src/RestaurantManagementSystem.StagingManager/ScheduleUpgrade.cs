namespace Rms.Staging;

internal static class ScheduleUpgrade
{
    internal static NativeJob Repin(string root, string runner, NativeJob previous, string candidate)
    {
        if (previous.Pin != NativeJob.Digest(root, runner, previous.Id, previous.Options))
            throw new InvalidDataException("Review changed runner or Compose files before updating.");
        var updated = NativeJob.Digest(root, runner, previous.Id, previous.Options, candidate);
        if (previous.Id == Job.Backup && previous.Pin[..64] != updated[..64])
            throw new InvalidDataException("Production Compose changed.");
        return previous with { Pin = updated };
    }

    internal static string Rewrite(dynamic definition, string xml, NativeJob next)
    {
        definition.XmlText = xml;
        if ((int)definition.Actions.Count != 1 || (int)definition.Actions[1].Type != 0)
            throw new InvalidDataException();
        string arguments = definition.Actions[1].Arguments;
        var previous = NativeJob.Parse(arguments.Split(' '));
        if (previous.Id != next.Id || previous.Options != next.Options)
            throw new InvalidDataException("Task options changed.");
        definition.Actions[1].Arguments = next.Arguments;
        return definition.XmlText;
    }
}
