using UnityEngine;

namespace AIDesktopPetty.Art.Scenes
{
    public enum SakuramachiActorAction
    {
        BuyRed,
        BuyWhite,
        Stretch,
        Sit,
        Creative,
        Lonely,
        Protective,
        Soft,
        SlightlyHappy
    }

    [DisallowMultipleComponent]
    public sealed class SakuramachiActorActions : MonoBehaviour
    {
        internal const string HomeId = "sakuramachi.home";
        private const string SeatId = "sakuramachi.bench";
        private const string LookoutId = "sakuramachi.lookout";

        [SerializeField] private VendingInteractionRunner vending;
        [SerializeField] private WorldActionQueue queue;
        [SerializeField] private WorldPOIRegistry registry;
        [SerializeField] private Animator animator;
        [SerializeField] private AnimationClip stretch;
        [SerializeField] private AnimationClip sit;
        [SerializeField] private AnimationClip creative;
        [SerializeField] private AnimationClip lonely;
        [SerializeField] private AnimationClip protective;
        [SerializeField] private AnimationClip soft;
        [SerializeField] private AnimationClip slightlyHappy;
        [SerializeField, Range(0f, 15f)] private float moodHeadPitch = 6f;
        [SerializeField] private int seatedFrame = 120;
        [SerializeField] private int standUpFrame = 283;
        [SerializeField] private int sitHomeFrame = 408;
        [SerializeField] private float seatedHeightOffset = 0.045f;
        [SerializeField] private int lookoutArrivalFrame = 120;
        [SerializeField] private int lookoutDepartureFrame = 320;
        [SerializeField] private int lookoutHomeFrame = 423;

        public bool IsInIdea =>
            isActiveAndEnabled && queue != null && queue.IsAccepting && !queue.IsBusy &&
            vending != null && !vending.IsRunning && CharacterActionPlayback.IsPlayingIdea(animator);

        public bool TryStart(SakuramachiActorAction action, out string error) =>
            TryStart(action, false, out error);

        internal bool TryStart(SakuramachiActorAction action, bool injectVendingFailure, out string error)
        {
            if (!IsInIdea)
            {
                error = "角色需要回到 Idea 待机才能开始这个动作";
                return false;
            }

            switch (action)
            {
                case SakuramachiActorAction.BuyRed:
                    return TryBuy(VendingInteractionRunner.RedId, injectVendingFailure, out error);
                case SakuramachiActorAction.BuyWhite:
                    return TryBuy(VendingInteractionRunner.WhiteId, injectVendingFailure, out error);
                case SakuramachiActorAction.Stretch:
                    return TryPlay(nameof(SakuramachiActorAction.Stretch), stretch, out error, keepFeetPlanted: true);
                case SakuramachiActorAction.Sit:
                    return TryPlay(nameof(SakuramachiActorAction.Sit), sit, out error,
                        targetId: SeatId, arrivalFrame: seatedFrame, departureFrame: standUpFrame,
                        returnFrame: sitHomeFrame, seatHeightOffset: seatedHeightOffset);
                case SakuramachiActorAction.Creative:
                    return TryPlay(nameof(SakuramachiActorAction.Creative), creative, out error, headPitch: moodHeadPitch);
                case SakuramachiActorAction.Lonely:
                    return TryPlay(nameof(SakuramachiActorAction.Lonely), lonely, out error, headPitch: moodHeadPitch,
                        targetId: LookoutId, arrivalFrame: lookoutArrivalFrame, departureFrame: lookoutDepartureFrame,
                        returnFrame: lookoutHomeFrame);
                case SakuramachiActorAction.Protective:
                    return TryPlay(nameof(SakuramachiActorAction.Protective), protective, out error, headPitch: moodHeadPitch);
                case SakuramachiActorAction.Soft:
                    return TryPlay(nameof(SakuramachiActorAction.Soft), soft, out error, headPitch: moodHeadPitch);
                case SakuramachiActorAction.SlightlyHappy:
                    return TryPlay(nameof(SakuramachiActorAction.SlightlyHappy), slightlyHappy, out error, headPitch: moodHeadPitch);
                default:
                    error = "未知的站台角色动作";
                    return false;
            }
        }

        private bool TryBuy(string poiId, bool injectVendingFailure, out string error)
        {
#if AIDP_LUA_TEST_PROFILE && DEVELOPMENT_BUILD
            if (injectVendingFailure)
                return vending.TryStartWithFirstMoveFailureForTest(poiId, out error);
#endif
            return vending.TryStart(poiId, out error);
        }

        private bool TryPlay(string state, AnimationClip clip, out string error,
            bool keepFeetPlanted = false, float headPitch = 0f, string targetId = null,
            int arrivalFrame = 0, int departureFrame = 0, int returnFrame = 0, float seatHeightOffset = 0f)
        {
            if (clip == null || registry == null)
            {
                error = "动作或站台站位未配置";
                return false;
            }

            if (!registry.TryGet(HomeId, out WorldPOI home, out error))
                return false;

            WorldPOI target = null;
            if (targetId != null && !registry.TryGet(targetId, out target, out error))
                return false;

            var playback = new CharacterActionPlayback.Request(
                state, clip, home, target, arrivalFrame, departureFrame, returnFrame,
                seatHeightOffset: seatHeightOffset, keepFeetPlanted: keepFeetPlanted,
                useExactTargetPoint: target != null, headPitch: headPitch);
            return queue.TryEnqueue(new WorldActionRequest(
                WorldActionKind.PlayEmote, parameter: state, timeoutSeconds: playback.TimeoutSeconds)
            {
                Choreography = playback
            }, out error);
        }
    }
}
