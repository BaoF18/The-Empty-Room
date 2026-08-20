using Microsoft.Extensions.Options;
using MongoDB.Driver;
using TheEmptyRoom.Infrastructure.Models;

namespace TheEmptyRoom.Infrastructure.Data;

public class MongoDbContext
{
    private readonly IMongoDatabase _database;
    private readonly MongoDbSettings _settings;

    public MongoDbContext(IOptions<MongoDbSettings> settings)
    {
        _settings = settings.Value;
        var client = new MongoClient(_settings.ConnectionString);
        _database = client.GetDatabase(_settings.DatabaseName);
        InitializeIndexes();
    }

    public IMongoCollection<User> Users => 
        _database.GetCollection<User>(_settings.UsersCollectionName);

    public IMongoDatabase Database => _database;

    private void InitializeIndexes()
    {
        try
        {
            var usersCollection = Users;

            var usernameIndexKeys = Builders<User>.IndexKeys.Ascending(u => u.Username);
            var usernameIndexOptions = new CreateIndexOptions { Unique = true, Name = "ux_users_username" };
            var usernameIndexModel = new CreateIndexModel<User>(usernameIndexKeys, usernameIndexOptions);

            var emailIndexKeys = Builders<User>.IndexKeys.Ascending(u => u.Email);
            var emailIndexOptions = new CreateIndexOptions { Unique = true, Name = "ux_users_email" };
            var emailIndexModel = new CreateIndexModel<User>(emailIndexKeys, emailIndexOptions);

            usersCollection.Indexes.CreateMany(new[] { usernameIndexModel, emailIndexModel });
        }
        catch
        {
            // Allow silent continuation if indexes already exist or connection initializes lazily
        }
    }
}
