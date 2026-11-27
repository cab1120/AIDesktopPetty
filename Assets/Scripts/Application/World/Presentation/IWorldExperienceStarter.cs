namespace AIDesktopPetty.Application.World
{
    public interface IWorldExperienceStarter
    {
        bool TryBeginExperience(
            WorldExperienceContext context,
            out string error);
    }
}
