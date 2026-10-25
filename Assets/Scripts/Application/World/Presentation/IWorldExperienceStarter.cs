using System;

namespace AIDesktopPetty.Application.World
{
    public interface IWorldExperienceStarter
    {
        bool TryBeginExperience(
            Func<bool> isCurrentWorld,
            out string error);
    }
}