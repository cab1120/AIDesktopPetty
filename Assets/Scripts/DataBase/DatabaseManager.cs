using System.IO;
using UnityEngine;
using SQLite4Unity3d;

public static class DatabaseManager
{
    public static SQLiteConnection Connection { get; private set; }

#if AIDP_LUA_TEST_PROFILE && !DEVELOPMENT_BUILD
#error AIDP_LUA_TEST_PROFILE requires a Development Build
#endif

    private static string ResolveDbPath()
    {
#if AIDP_LUA_TEST_PROFILE && DEVELOPMENT_BUILD
        string testFolder = Path.GetFullPath(
            Path.Combine(Application.dataPath, "..", "LuaTestData"));
        Directory.CreateDirectory(testFolder);
        return Path.Combine(testFolder, "iroha_ai.db");
#else
        return Path.Combine(Application.persistentDataPath, "iroha_ai.db");
#endif
    }

    public static void Initialize()
    {
        if (Connection != null)
            return;

        try
        {
            string path = ResolveDbPath();
            if (File.Exists(path))
                DatabaseSchemaMigrator.BackupBeforeMigration(path);

            Connection = new SQLiteConnection(path);
            DatabaseSchemaMigrator.Migrate(Connection);
            CreateTables();
            Debug.Log($"Database initialized: {path}");
        }
        catch
        {
            Connection?.Close();
            Connection = null;
            throw;
        }
    }

    private static void CreateTables()
    {
        Connection.CreateTable<UserData>();
        Connection.CreateTable<CharacterProfileData>();
        Connection.CreateTable<UserCharacterStateData>();
        Connection.CreateTable<EmotionRecord>();
        Connection.CreateTable<ChatMessageData>();
        Connection.CreateTable<InteractionEventData>();
    }

    public static void Close()
    {
        Connection?.Close();
        Connection = null;
    }
}
