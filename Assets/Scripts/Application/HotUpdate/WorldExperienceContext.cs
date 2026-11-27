using System;

namespace AIDesktopPetty.Application.World
{
    public sealed class WorldExperienceContext
    {
        private readonly SessionSnapshot session;
        private readonly Func<bool> isOriginalWorld;

        public WorldScope Scope { get; }
        public LuaRuntimeService Lua { get; }
        public string ContentVersion { get; }

        public WorldExperienceContext(
            WorldScope scope,
            SessionSnapshot session,
            LuaRuntimeService lua,
            Func<bool> isOriginalWorld)
        {
            Scope = scope ?? throw new ArgumentNullException(nameof(scope));
            if (lua == null)
                throw new ArgumentNullException(nameof(lua));

            this.session = session;
            this.isOriginalWorld = isOriginalWorld
                                   ?? throw new ArgumentNullException(nameof(isOriginalWorld));

            Lua = lua;
            ContentVersion = lua.ContentVersion;
        }

        public bool IsCurrent =>
            isOriginalWorld() &&
            GlobalSession.IsCurrent(session) &&
            Lua != null &&
            Lua.IsReady &&
            Lua.ContentVersion == ContentVersion;
    }
}