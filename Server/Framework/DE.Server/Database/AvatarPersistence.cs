using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using DE.Server.Entities;
using MongoDB.Bson;
using MongoDB.Driver;

namespace DE.Server.Database
{
    /// <summary>按 Avatar Guid 保存持久化属性快照；只有不存在的文档返回 null，损坏的数据必须使登录失败。</summary>
    public static class AvatarPersistence
    {
        private const int SchemaVersion = 1;

        public static async Task<byte[]> LoadAsync(DatabaseService database, Guid avatarId, CancellationToken cancellationToken)
        {
            var collection = GetCollection(database, avatarId);
            var document = await collection.Find(Builders<BsonDocument>.Filter.Eq("_id", avatarId.ToString("D")))
                .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            if (document == null)
            {
                return null;
            }
            if (!document.TryGetValue("schemaVersion", out var schema) || !schema.IsInt32 || schema.AsInt32 != SchemaVersion
                || !document.TryGetValue("snapshot", out var snapshot) || !snapshot.IsBsonBinaryData
                || snapshot.AsBsonBinaryData.SubType != BsonBinarySubType.Binary
                || !document.TryGetValue("savedAtUtc", out var savedAt) || !savedAt.IsValidDateTime
                || !document.TryGetValue("lastLogoutId", out var lastLogout) || !lastLogout.IsString
                || !Guid.TryParseExact(lastLogout.AsString, "D", out Guid lastLogoutId) || lastLogoutId == Guid.Empty)
            {
                throw new InvalidDataException($"Avatar persistence document is invalid, avatarId={avatarId}.");
            }
            byte[] bytes = (byte[])snapshot.AsBsonBinaryData.Bytes.Clone();
            ValidateSnapshot(bytes);
            // The generated reader validates the selected property tree and expected Guid before Initialize runs.
            return bytes;
        }

        public static async Task SaveAsync(
            DatabaseService database, Guid avatarId, byte[] snapshot, Guid expectedToken, Guid logoutId, CancellationToken cancellationToken)
        {
            var collection = GetCollection(database, avatarId);
            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }
            if (logoutId == Guid.Empty)
            {
                throw new ArgumentException("Logout identity must not be empty.", nameof(logoutId));
            }
            byte[] bytes = (byte[])snapshot.Clone();
            ValidateSnapshot(bytes);
            var filter = Builders<BsonDocument>.Filter.Eq("_id", avatarId.ToString("D"))
                & Builders<BsonDocument>.Filter.Eq("schemaVersion", SchemaVersion)
                & (Builders<BsonDocument>.Filter.Eq("lastLogoutId", expectedToken.ToString("D"))
                    | Builders<BsonDocument>.Filter.Eq("lastLogoutId", logoutId.ToString("D")));
            var update = Builders<BsonDocument>.Update
                .Set("schemaVersion", SchemaVersion)
                .Set("snapshot", new BsonBinaryData(bytes))
                .Set("lastLogoutId", logoutId.ToString("D"))
                .Set("savedAtUtc", DateTime.UtcNow);
            // A retry may replace its own result, but cannot overwrite a later logout after its token advances.
            // A stale upsert collides with the existing _id and fails instead of replacing the newer snapshot.
            var result = await collection.UpdateOneAsync(filter, update, new UpdateOptions { IsUpsert = true }, cancellationToken)
                .ConfigureAwait(false);
            if (!result.IsAcknowledged || (result.MatchedCount != 1 && result.UpsertedId == null))
            {
                throw new InvalidOperationException($"Avatar persistence write was not confirmed, avatarId={avatarId}.");
            }
        }

        private static IMongoCollection<BsonDocument> GetCollection(DatabaseService database, Guid avatarId)
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }
            if (avatarId == Guid.Empty)
            {
                throw new ArgumentException("Avatar identity must not be empty.", nameof(avatarId));
            }
            // Explicit acknowledgement overrides connection-string write policies; unchanged retry writes are successful.
            return database.Database.GetCollection<BsonDocument>("avatars").WithWriteConcern(WriteConcern.WMajority);
        }

        private static void ValidateSnapshot(byte[] bytes)
        {
            if (bytes.Length > EntitySerializationLimits.MaximumPacketBytes)
            {
                throw new InvalidDataException("Avatar persistence snapshot exceeds the packet limit.");
            }
            var reader = new EntityPropertyReader(bytes, 0, bytes.Length);
            if (!reader.TryReadUInt16(out ushort version) || version != 4
                || !reader.TryReadByte(out byte profile) || profile != (byte)EntitySerializationProfile.Persistent
                || !reader.TryReadByte(out byte mode) || mode != (byte)EntitySerializationMode.Snapshot
                || !reader.TryReadUInt32(out uint size) || !reader.TryReadUInt64(out ulong start)
                || !reader.TryReadUInt64(out ulong end) || start != end || size != reader.Remaining
                || !reader.TryReadUInt16(out ushort count) || count == 0)
            {
                throw new InvalidDataException("Avatar persistence snapshot header is invalid.");
            }
        }
    }
}
