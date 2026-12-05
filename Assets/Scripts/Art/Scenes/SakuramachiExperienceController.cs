
using AIDesktopPetty.Application.World;
using UnityEngine;

namespace AIDesktopPetty.Art.Scenes
{
    public enum WorldExperiencePhase
    {
        Inactive,
        Intro,
        Interactive,
        Stopping
    }

    public sealed class SakuramachiExperienceController
        : MonoBehaviour
    {
        [Header("欢迎演出")]
        [SerializeField]
        private WelcomeSequenceController welcome;

        [Header("世界角色")]
        [SerializeField]
        private CharacterFacade character;

        [SerializeField]
        private WorldPOIRegistry registry;

        [SerializeField]
        private WorldActionQueue actionQueue;

        [SerializeField]
        private VendingInteractionRunner vendingRunner;

        private WorldExperienceContext context;

        private WorldExperiencePhase phase =
            WorldExperiencePhase.Inactive;

        public WorldExperiencePhase Phase => phase;

        public bool TryBegin(
            WorldExperienceContext experienceContext,
            out string error)
        {
            if (phase != WorldExperiencePhase.Inactive)
            {
                error = "世界体验已启动";
                return false;
            }

            if (welcome == null ||
                character == null ||
                registry == null ||
                actionQueue == null ||
                vendingRunner == null)
            {
                error = "世界体验组件引用不完整";
                return false;
            }

            if (actionQueue.IsAccepting)
            {
                error = "ActionQueue 已提前激活，请关闭独立测试模式";
                return false;
            }

            if (experienceContext == null || !experienceContext.IsCurrent)
            {
                error = "当前世界或会话已失效";
                return false;
            }

            // 角色与 POI 已经处于加载后的世界中。
            if (!registry.TryBuild(out error))
                return false;

            if (!registry.TryGet(SakuramachiActorActions.HomeId, out WorldPOI home, out error) ||
                !character.TryActivate(out error, home.StandPoint))
            {
                registry.Clear();
                return false;
            }

            context = experienceContext;
            vendingRunner.Bind(context);
            phase = WorldExperiencePhase.Intro;

            welcome.Finished += OnWelcomeFinished;

            if (!welcome.TryPlay(out error))
            {
                StopExperience();
                return false;
            }

            error = null;
            return true;
        }

        private void OnWelcomeFinished(WelcomeEndReason reason)
        {
            if (phase != WorldExperiencePhase.Intro)
                return;

            if (!context.IsCurrent)
            {
                StopExperience();
                return;
            }

            if (reason == WelcomeEndReason.Completed ||
                reason == WelcomeEndReason.Skipped)
            {
                // 镜头已由 Welcome 恢复。
                // 从现在开始允许普通角色命令。
                phase = WorldExperiencePhase.Interactive;

                actionQueue.Activate(() =>
                    phase == WorldExperiencePhase.Interactive &&
                    context.IsCurrent);

                Debug.Log("[WorldExperience] 已进入 Interactive");
            }
            else
            {
                // 不把异常中断误报为演出成功。
                // 保持动作入口关闭，由上层决定重试或退出。
                Debug.LogError(
                    "[WorldExperience] 欢迎演出异常中断，" +
                    "尚未开放普通交互");
            }
        }


        public void StopExperience()
        {
            // 未启动或正在停用时，直接返回。
            // 防止 OnDisable 再次执行清理。
            if (phase == WorldExperiencePhase.Inactive ||
                phase == WorldExperiencePhase.Stopping)
            {
                return;
            }

            phase = WorldExperiencePhase.Stopping;

            // 注意：Unity 对象不用 ?. 调用
            if (vendingRunner != null)
                vendingRunner.Unbind();

            if (actionQueue != null)
                actionQueue.Deactivate();

            if (welcome != null)
            {
                welcome.Finished -= OnWelcomeFinished;
                welcome.AbortForWorldExit();
            }

            if (character != null)
                character.Deactivate();

            if (registry != null)
                registry.Clear();

            context = null;
            phase = WorldExperiencePhase.Inactive;
        }


        private void OnDisable()
        {
            StopExperience();
        }
    }
}
