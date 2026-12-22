using HeritageTrail.Web.Models;
using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Common;

internal static class EditRevision
{
    // Match the revision inside the write itself. A separate check followed by an unconditional
    // update would leave a window for another editor to save between the two operations.
    public static FilterDefinition<T> Matches<T>(long? revision) where T : RevisionedDocument
    {
        var filter = Builders<T>.Filter;
        if (revision is null or < 0) return filter.Where(_ => false);
        var exact = filter.Eq(item => item.Revision, revision.Value);
        return revision == 0 ? exact | filter.Exists(item => item.Revision, false) : exact;
    }
}
