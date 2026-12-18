using MongoDB.Driver;

namespace HeritageTrail.Web.Application.Common;

internal static class MongoErrors
{
    // Inserts report a write error. FindOneAndUpdate can report the same conflict as a command error.
    public static bool IsDuplicateKey(MongoException error) =>
        error is MongoWriteException { WriteError.Category: ServerErrorCategory.DuplicateKey }
            or MongoCommandException { Code: 11000 };
}
