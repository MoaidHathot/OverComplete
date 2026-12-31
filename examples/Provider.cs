using System.Collections.Generic;
using OverComplete;

public sealed class RegionProvider : ICompletionProvider
{
    public IEnumerable<Suggestion> Complete(ProviderContext context)
    {
        if (context.Arguments.Count == 0 || context.Arguments[^1] != "--region") yield break;
        yield return new Suggestion("west", "West region");
        yield return new Suggestion("north", "North region");
    }
}
