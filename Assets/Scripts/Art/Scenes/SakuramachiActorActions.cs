using UnityEngine;

namespace AIDesktopPetty.Art.Scenes
{
    public enum SakuramachiActorAction
    {
        BuyRed,
        BuyWhite,
        Stretch,
        Sit
    }

    [DisallowMultipleComponent]
    public sealed class SakuramachiActorActions : MonoBehaviour
    {
        internal const string HomeId = "sakuramachi.home";
        private const string SeatId = "sakuramachi.bench";

        [SerializeField] private VendingInteractionRunner vending;
        [SerializeField] private WorldActionQueue queue;
        [SerializeField] private WorldPOIRegistry registry;
        [SerializeField] private Animator animator;
        [SerializeField] private AnimationClip stretch;
        [SerializeField] private AnimationClip sit;
        [SerializeField] private int seatedFrame = 120;
        [SerializeField] private int standUpFrame = 283;
        [SerializeField] private int sitHomeFrame = 408;
        [SerializeField] private float seatedHeightOffset = 0.045f;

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
                    return TryPlay("Stretch", stretch, false, out error);
                case SakuramachiActorAction.Sit:
                    return TryPlay("Sit", sit, true, out error);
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

        private bool TryPlay(string state, AnimationClip clip, bool usesSeat, out string error)
        {
            if (clip == null || registry == null)
            {
                error = "动作或站台站位未配置";
                return false;
            }

            if (!registry.TryGet(HomeId, out WorldPOI home, out error))
                return false;

            WorldPOI seat = null;
            if (usesSeat && !registry.TryGet(SeatId, out seat, out error))
                return false;

            var playback = new CharacterActionPlayback.Request(
                state, clip, home, seat, seatedFrame, standUpFrame, sitHomeFrame,
                seatHeightOffset: usesSeat ? seatedHeightOffset : 0f, keepFeetPlanted: !usesSeat,
                useExactTargetPoint: usesSeat);
            return queue.TryEnqueue(new WorldActionRequest(
                WorldActionKind.PlayEmote, parameter: state, timeoutSeconds: playback.TimeoutSeconds)
            {
                Choreography = playback
            }, out error);
        }
    }
}
