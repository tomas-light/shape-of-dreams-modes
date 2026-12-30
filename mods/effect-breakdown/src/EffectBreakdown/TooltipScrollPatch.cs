using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace EffectBreakdown
{
    [HarmonyPatch]
    internal static class TooltipScrollPatch
    {
        private static readonly Action<UI_TooltipManager, bool> ClampToSafeZone =
            AccessTools.MethodDelegate<Action<UI_TooltipManager, bool>>(
                AccessTools.Method(typeof(UI_TooltipManager), "ClampToSafeZone"));
        private static readonly Action<ControlManager, IInteractable, bool> SetFocusedInteractable =
            AccessTools.MethodDelegate<Action<ControlManager, IInteractable, bool>>(
                AccessTools.Method(typeof(ControlManager), "SetFocusedInteractable"));
        private static readonly Action<DewPlayer, CastInfo> DispatchSampleCast =
            AccessTools.MethodDelegate<Action<DewPlayer, CastInfo>>(
                AccessTools.Method(typeof(DewPlayer), "DispatchSample_Cast"));
        private static readonly Action<ControlManager, SampleCastInfoContext?> SetSampleContext =
            AccessTools.MethodDelegate<Action<ControlManager, SampleCastInfoContext?>>(
                AccessTools.PropertySetter(typeof(ControlManager), nameof(ControlManager.localSampleContext)));
        private static readonly MethodInfo GetMousePressedCached =
            AccessTools.Method(typeof(InputManager), "GetMousePressedCached");
        private static readonly Func<InputManager, MouseButton, bool> ReadMousePressed =
            AccessTools.MethodDelegate<Func<InputManager, MouseButton, bool>>(GetMousePressedCached);
        private static readonly FieldInfo TriggerFlagField = AccessTools.Field(typeof(DewInputTrigger), "_flag");
        private static readonly AccessTools.FieldRef<DewInputTrigger, bool> TriggerFlag =
            AccessTools.FieldRefAccess<DewInputTrigger, bool>(TriggerFlagField);
        private static readonly ConditionalWeakTable<DewInputTrigger, WheelBindingState> _heldWheelBindings =
            new ConditionalWeakTable<DewInputTrigger, WheelBindingState>();

        private sealed class WheelBindingState
        {
            internal bool Held;
            internal int SkippedFrame = -1;
            internal int SuppressedReleaseFrame = -1;
        }

        private static TooltipScrollBody _body;
        private static bool _holdingTooltip;
        private static int _wheelTargetFrame = -1;
        private static TooltipScrollBody _wheelTarget;
        private static bool _mouseBindingFilterInstalled;
        private static bool _consumedInputFilterInstalled;

        internal static bool MouseWheelRoutingAvailable => _mouseBindingFilterInstalled && _consumedInputFilterInstalled;

        internal static bool MovingEssence
        {
            get
            {
                var edit = ManagerBase<EditSkillManager>.softInstance;
                return edit != null && (IsDraggingEssence(edit) || edit.mode == EditSkillManager.ModeType.EquipGem);
            }
        }

        // A despawned Unity object can still pass the CLR type check after EndDrag.
        internal static bool IsDraggingEssence(EditSkillManager edit) =>
            edit.draggingObject is Gem gem && gem != null && gem.isActive;

        [HarmonyPostfix]
        [HarmonyPatch(typeof(UI_TooltipManager), "Show")]
        private static void OnShow(UI_TooltipManager __instance)
        {
            // Gamepad slot selection can show a tooltip directly, outside LateUpdate.
            if (MovingEssence)
            {
                __instance.Hide();
                return;
            }

            GameObject section = __instance.skillTooltip.activeInHierarchy ? __instance.skillTooltip :
                __instance.gemTooltip.activeInHierarchy ? __instance.gemTooltip : null;
            bool comparison = section == null;
            if (comparison)
                section = __instance.skillEquipTooltip.activeInHierarchy ? __instance.skillEquipTooltip :
                    __instance.gemEquipTooltip.activeInHierarchy ? __instance.gemEquipTooltip : null;
            if (section == null || __instance.safeZone == null)
                return;

            _body = TooltipScrollBody.Create(__instance, section, comparison);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(UI_TooltipManager), nameof(UI_TooltipManager.Hide))]
        private static void OnHide(UI_TooltipManager __instance)
        {
            if (_body?.Manager == __instance)
                Clear();
        }

        [HarmonyPatch]
        private static class RefreshDynamicRows
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(UI_Tooltip_EquippedGemDescriber),
                    nameof(UI_Tooltip_EquippedGemDescriber.OnSetup));
                yield return AccessTools.Method(typeof(UI_Tooltip_SkillStarDescriber),
                    nameof(UI_Tooltip_SkillStarDescriber.OnSetup));
            }

            private static void Prefix(UI_Tooltip_BaseObj __instance)
            {
                // OnEnable also runs before Show creates a new scroll body.
                var manager = SingletonBehaviour<UI_TooltipManager>.softInstance;
                if (manager == null || !ReferenceEquals(manager.currentObjects, __instance.currentObjects))
                    return;

                // These two lists destroy and recreate all their rows every refresh.
                // Destroy is deferred, so exclude old rows from this frame's layout.
                foreach (Transform row in __instance.transform)
                    row.gameObject.SetActive(false);
                _body?.InvalidateLayout();
            }
        }

        private static void UpdateHoveredTooltip(UI_TooltipManager manager)
        {
            if (_body?.Manager != manager || !CapturesMouse())
                manager.UpdateTooltip();
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(UI_TooltipManager), "LateUpdate")]
        private static bool BeforeLateUpdate(UI_TooltipManager __instance,
            out (TooltipScrollBody Body, IShowTooltip Source, float Offset) __state)
        {
            __state = default;
            if (MovingEssence)
            {
                // Leave the hover refresh pending until the drop or cancellation.
                if (__instance.isShowing)
                    __instance.Hide();
                return false;
            }

            var body = _body;
            if (body == null || body.Manager != __instance || !__instance.isShowing)
                return true;

            IShowTooltip source = __instance.lastTarget;
            UpdateBodyLayout(body, source);

            bool overTooltip = CapturesMouse();
            if (body.CanScrollWithMouse)
            {
                float wheel = Input.mouseScrollDelta.y;
                if (wheel != 0f && GetMouseWheelTarget() == body)
                    body.Scroll(-wheel * 90f);
            }

            if (body.CanScroll && DewInput.currentMode == InputMode.Gamepad)
            {
                float stick = DewInput.GetRightJoystick().y;
                if (Mathf.Abs(stick) > 0.2f)
                    body.Scroll(-stick * 700f * Time.unscaledDeltaTime);
            }

            if (_holdingTooltip && !overTooltip)
                __instance.UpdateTooltip();
            _holdingTooltip = overTooltip;
            __state = (body, source, body.ScrollOffset);
            return true;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(UI_TooltipManager), "LateUpdate")]
        private static void AfterLateUpdate(UI_TooltipManager __instance,
            (TooltipScrollBody Body, IShowTooltip Source, float Offset) __state)
        {
            var body = _body;
            if (body == null || body == __state.Body || body.Manager != __instance || !__instance.isShowing)
                return;

            IShowTooltip source = __instance.lastTarget;
            UpdateBodyLayout(body, source);
            if (body.CanScroll && __state.Offset > 0f && source == __state.Source && body.MatchesContent(__state.Body))
                body.Scroll(__state.Offset);

            _holdingTooltip = CapturesMouse();
        }

        private static void UpdateBodyLayout(TooltipScrollBody body, IShowTooltip source)
        {
            RectTransform sourceRect = DewInput.currentMode == InputMode.KeyboardAndMouse &&
                source is Component component && component != null ? component.transform as RectTransform : null;
            bool preferAbove = source is UI_InGame_SkillButton || source is UI_InGame_GemSlot;
            if (body.UpdateLayout(sourceRect, preferAbove))
                ClampToSafeZone(body.Manager, false);
            body.AlignToSource();
        }

        private static bool CapturesMouse() => _body?.CapturesMouse(Input.mousePosition) == true;

        private static TooltipScrollBody GetMouseWheelTarget()
        {
            if (MovingEssence)
                return null;

            int frame = Time.frameCount;
            if (_wheelTargetFrame != frame)
            {
                _wheelTargetFrame = frame;
                var body = _body;
                // The game polls the wheel before the tooltip's LateUpdate. Share one decision.
                _wheelTarget = body?.CanScrollWithMouse == true &&
                    (body.CapturesMouse(Input.mousePosition) || IsOverSourceWithFreeWheel(body.Manager.lastTarget))
                    ? body : null;
            }
            return _wheelTarget;
        }

        private static bool IsOverSourceWithFreeWheel(IShowTooltip source)
        {
            if (source == null || EventSystem.current == null)
                return false;

            var hits = Dew.RaycastAllUIElementsBelowCursor(out var hitList);
            GameObject hit = hits.Count == 0 ? null : hits[0].gameObject;
            hitList.Return();
            return hit != null && hit.GetComponentInParent<IShowTooltip>() == source && !HasScrollableList(hit);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(DewInput), nameof(DewInput.IsGameRelatedMouseInputValid))]
        private static bool BeforeGameMouseInput(ref bool __result)
        {
            if (!CapturesMouse())
                return true;

            __result = false;
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(DewInput), "GetMouseButtonDown_Imp")]
        private static bool BeforeDirectMousePress(MouseButton __0, ref bool __result)
        {
            if (!ClaimsWheelButton(__0))
                return BeforeGameMouseInput(ref __result);

            __result = false;
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(DewInput), "IsMousePressedCached")]
        private static bool BeforeDirectMouseHold(MouseButton __0, ref bool __result)
        {
            if (!ClaimsWheelButton(__0))
                return true;

            __result = false;
            return false;
        }

        [HarmonyTranspiler]
        [HarmonyPatch(typeof(InputManager), "ProcessCheckedItems_KBM")]
        private static IEnumerable<CodeInstruction> FilterMouseBindings(IEnumerable<CodeInstruction> instructions)
        {
            _mouseBindingFilterInstalled = false;
            var code = new List<CodeInstruction>(instructions);
            var field = AccessTools.Field(typeof(DewInputTrigger), nameof(DewInputTrigger.checkGameAreaForMouse));
            int area = code.FindIndex(instruction => instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, field));
            int pressed = code.FindIndex(instruction =>
                instruction.opcode == OpCodes.Call && Equals(instruction.operand, GetMousePressedCached));
            int keyStore = code.FindIndex(StoresTriggerFlag);
            int mouseStore = code.FindLastIndex(StoresTriggerFlag);
            var mouseField = AccessTools.Field(typeof(PCBind), nameof(PCBind.mouse));
            if (area < 1 || pressed < 2 || keyStore < 0 || keyStore >= pressed || pressed >= area ||
                mouseStore <= area || code[pressed - 1].opcode != OpCodes.Ldfld ||
                !Equals(code[pressed - 1].operand, mouseField))
            {
                Debug.LogWarning("[Effect Breakdown] Could not locate the game's keyboard and mouse binding checks.");
                return code;
            }

            var loadTrigger = code[area - 1];
            var loadBind = code[pressed - 2];
            ReplaceWithCall(code[area], nameof(ShouldCheckMouseArea));
            ReplaceWithCall(code[keyStore], nameof(SetActiveKeyBinding));
            ReplaceCallWithArguments(code, mouseStore, nameof(SetActiveMouseBinding), Copy(loadBind),
                new CodeInstruction(OpCodes.Ldfld, mouseField));
            ReplaceCallWithArguments(code, pressed, nameof(CheckMouseBinding), Copy(loadTrigger));
            _mouseBindingFilterInstalled = true;
            return code;
        }

        private static bool StoresTriggerFlag(CodeInstruction instruction) =>
            instruction.opcode == OpCodes.Stfld && Equals(instruction.operand, TriggerFlagField);

        private static CodeInstruction Copy(CodeInstruction instruction) =>
            new CodeInstruction(instruction.opcode, instruction.operand);

        private static void ReplaceWithCall(CodeInstruction instruction, string method)
        {
            instruction.opcode = OpCodes.Call;
            instruction.operand = AccessTools.Method(typeof(TooltipScrollPatch), method);
        }

        private static void ReplaceCallWithArguments(List<CodeInstruction> code, int index, string method,
            params CodeInstruction[] arguments)
        {
            var call = code[index];
            arguments[0].labels.AddRange(call.labels);
            arguments[0].blocks.AddRange(call.blocks);
            call.labels.Clear();
            call.blocks.Clear();
            ReplaceWithCall(call, method);
            code.InsertRange(index, arguments);
        }

        private static bool ShouldCheckMouseArea(DewInputTrigger trigger) =>
            trigger.checkGameAreaForMouse || CapturesMouse();

        [HarmonyTranspiler]
        [HarmonyPatch(typeof(InputManager), "CleanupConsumedInputs")]
        private static IEnumerable<CodeInstruction> ReleaseClaimedWheelBindings(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            _consumedInputFilterInstalled = code.Exists(instruction =>
                instruction.opcode == OpCodes.Call && Equals(instruction.operand, GetMousePressedCached));
            if (!_consumedInputFilterInstalled)
            {
                Debug.LogWarning("[Effect Breakdown] Could not locate the game's consumed mouse binding check.");
                return code;
            }

            return code.MethodReplacer(GetMousePressedCached,
                AccessTools.Method(typeof(TooltipScrollPatch), nameof(IsGameMouseBindingStillHeld)));
        }

        private static bool IsGameMouseBindingStillHeld(InputManager input, MouseButton button) =>
            ReadMousePressed(input, button) && !ClaimsWheelButton(button);

        private static bool CheckMouseBinding(InputManager input, MouseButton button, DewInputTrigger trigger)
        {
            bool pressed = ReadMousePressed(input, button);
            if (!pressed || !ClaimsWheelButton(button))
                return pressed;

            if (_heldWheelBindings.TryGetValue(trigger, out var state) && state.Held)
                state.SkippedFrame = Time.frameCount;
            return false;
        }

        private static void SetActiveKeyBinding(DewInputTrigger trigger, bool active)
        {
            _heldWheelBindings.Remove(trigger);
            TriggerFlag(trigger) = active;
        }

        private static void SetActiveMouseBinding(DewInputTrigger trigger, bool active, MouseButton button)
        {
            if (!IsWheelButton(button))
                _heldWheelBindings.Remove(trigger);
            else if (!TriggerFlag(trigger))
            {
                var state = _heldWheelBindings.GetValue(trigger, _ => new WheelBindingState());
                state.Held = true;
                state.SkippedFrame = -1;
                state.SuppressedReleaseFrame = -1;
            }

            TriggerFlag(trigger) = active;
        }

        private static bool IsWheelButton(MouseButton button) =>
            button == MouseButton.ScrollUp || button == MouseButton.ScrollDown;

        private static bool ClaimsWheelButton(MouseButton button) =>
            IsWheelButton(button) && GetMouseWheelTarget() != null;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(DewInputTrigger), "Update")]
        private static void SuppressSkippedWheelRelease(DewInputTrigger __instance, bool ____flag,
            ref bool ____isSuppressed)
        {
            if (DewInput.currentMode != InputMode.KeyboardAndMouse)
            {
                _heldWheelBindings.Remove(__instance);
                return;
            }
            if (____flag || !_heldWheelBindings.TryGetValue(__instance, out var state))
                return;

            // Only a previously active wheel binding can produce an artificial release.
            if (state.Held && state.SkippedFrame == Time.frameCount)
            {
                state.Held = false;
                state.SuppressedReleaseFrame = Time.frameCount;
                ____isSuppressed = true;
                return;
            }
            _heldWheelBindings.Remove(__instance);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(ControlManager), "UpdateInteractableFocus")]
        private static bool BeforeWorldFocus(ControlManager __instance)
        {
            // Slots can be dragged without entering edit mode. In that case the
            // game would also open a ground interaction panel under the cursor.
            if (!MovingEssence && !CapturesMouse())
                return true;

            SetFocusedInteractable(__instance, null, false);
            return false;
        }

        [HarmonyPatch]
        private static class WorldCursorActions
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(ControlManager), nameof(ControlManager.GetHighlightableOnCursor));
                yield return AccessTools.Method(typeof(ControlManager), nameof(ControlManager.GetInteractableOnCursor));
                yield return AccessTools.Method(typeof(ControlManager), nameof(ControlManager.CastAbilityAtCursor));
                yield return AccessTools.Method(typeof(ControlManager), "DoAttackMoveAtCursor");
                yield return AccessTools.Method(typeof(ControlManager), "DoAttackInPlaceAtCursor");
                yield return AccessTools.Method(typeof(ControlManager), "MoveToCursor");
                yield return AccessTools.Method(typeof(ControlManager), "SendPingPC");
                yield return AccessTools.Method(typeof(DewPlayer), "DispatchSample_Update");
            }

            private static bool Prefix() => !CapturesMouse();
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(ControlManager), "GetCharInputOfMove")]
        private static void StopCursorMovement(ref bool ____isContinuousMove)
        {
            if (____isContinuousMove && CapturesMouse())
                ____isContinuousMove = false;
        }

        [HarmonyTranspiler]
        [HarmonyPatch(typeof(ControlManager), "GetCharInputOfCast")]
        private static IEnumerable<CodeInstruction> FilterDirectionalCastOnRelease(IEnumerable<CodeInstruction> instructions)
        {
            return instructions.MethodReplacer(
                AccessTools.Method(typeof(ControlManager), nameof(ControlManager.CastAbilityInDirectionOfMovement)),
                AccessTools.Method(typeof(TooltipScrollPatch), nameof(CastInMovementDirectionOnRelease)));
        }

        private static bool CastInMovementDirectionOnRelease(ControlManager control, AbilityTrigger trigger)
        {
            return (!CapturesMouse() || !HasMouseRelease(control.state.castKey)) &&
                control.CastAbilityInDirectionOfMovement(trigger);
        }

        [HarmonyTranspiler]
        [HarmonyPatch(typeof(ControlManager), "ProcessCastInfoSampling")]
        private static IEnumerable<CodeInstruction> FilterSampleCast(IEnumerable<CodeInstruction> instructions)
        {
            return instructions
                .MethodReplacer(
                    AccessTools.Method(typeof(ControlManager), nameof(ControlManager.GetCastInfo)),
                    AccessTools.Method(typeof(TooltipScrollPatch), nameof(PreserveSampleAim)))
                .MethodReplacer(
                    AccessTools.Method(typeof(DewPlayer), "DispatchSample_Cast"),
                    AccessTools.Method(typeof(TooltipScrollPatch), nameof(DispatchSampleOrDisarm)));
        }

        private static CastInfo PreserveSampleAim(ControlManager control, CastMethodData method,
            AbilityTargetValidator validator, CastInfo previous) =>
            CapturesMouse() ? previous : control.GetCastInfo(method, validator, previous);

        private static void DispatchSampleOrDisarm(DewPlayer player, CastInfo info)
        {
            var control = ManagerBase<ControlManager>.softInstance;
            SampleCastInfoContext? context = control != null ? control.localSampleContext : null;
            if (!CapturesMouse() && !IsSuppressedSampleRelease(context))
            {
                DispatchSampleCast(player, info);
                return;
            }

            if (context is SampleCastInfoContext sample)
            {
                if (HasIndependentSampleInput(sample))
                {
                    DispatchSampleCast(player, info);
                    return;
                }

                // Consume a blocked release so it cannot automatically cast when the pointer leaves.
                sample.castOnButton = SampleCastInfoContext.CastOnButtonType.None;
                sample.castKey = null;
                sample.isCastKeyArmedBySkillButtonPress = false;
                SetSampleContext(control, sample);
            }
        }

        private static bool IsSuppressedSampleRelease(SampleCastInfoContext? context)
        {
            return context is SampleCastInfoContext sample &&
                sample.castOnButton == SampleCastInfoContext.CastOnButtonType.ByButtonRelease &&
                sample.castKey != null && _heldWheelBindings.TryGetValue(sample.castKey, out var state) &&
                state.SuppressedReleaseFrame == Time.frameCount;
        }

        private static bool HasIndependentSampleInput(SampleCastInfoContext sample)
        {
            if (DewInput.GetButtonDown(DewSave.profileMain.controls.attackInPlace, checkGameAreaForMouse: false) ||
                DewInput.GetButtonDown(MouseButton.Left, checkGameArea: false))
                return true;

            var trigger = sample.castKey;
            if (trigger == null)
                return false;

            return sample.castOnButton == SampleCastInfoContext.CastOnButtonType.ByButtonPress && trigger.down ||
                sample.castOnButton == SampleCastInfoContext.CastOnButtonType.ByButtonRelease && trigger.up &&
                !HasMouseRelease(trigger.binding?.Invoke());
        }

        private static bool HasMouseRelease(DewBinding binding)
        {
            if (binding?.pcBinds == null)
                return false;

            foreach (var bind in binding.pcBinds)
            {
                if (bind.mouse != MouseButton.None && DewInput.GetButtonUp(bind.mouse, checkGameArea: false))
                    return true;
            }
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(EditSkillManager), nameof(EditSkillManager.EndDrag))]
        private static void BeforeDrop(EditSkillManager __instance, ref bool isCancel)
        {
            if (!isCancel && __instance.draggingObject is SkillTrigger && CapturesMouse())
                isCancel = true;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(UI_TooltipManager), "HandleRefreshTooltip", new[] { typeof(IInteractable) })]
        private static bool BeforeWorldTooltipRefresh(UI_TooltipManager __instance) =>
            _body?.Manager != __instance || !CapturesMouse();

        private static bool HasScrollableList(GameObject hit)
        {
            var list = hit != null ? hit.GetComponentInParent<ScrollRect>() : null;
            if (list == null || !list.isActiveAndEnabled || list.content == null)
                return false;

            Rect view = (list.viewport != null ? list.viewport : (RectTransform)list.transform).rect;
            Rect content = list.content.rect;
            return (list.vertical && content.height > view.height + 0.1f) ||
                (list.horizontal && content.width > view.width + 0.1f);
        }

        [HarmonyPatch]
        private static class TrackPointerHover
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(IShowTooltip),
                    typeof(IPointerEnterHandler).FullName + "." + nameof(IPointerEnterHandler.OnPointerEnter));
                yield return AccessTools.Method(typeof(IShowTooltip),
                    typeof(IPointerExitHandler).FullName + "." + nameof(IPointerExitHandler.OnPointerExit));
                foreach (Type slot in new[] { typeof(UI_InGame_SkillButton), typeof(UI_InGame_SkillButton_EditSkill), typeof(UI_InGame_GemSlot) })
                {
                    yield return AccessTools.Method(slot, nameof(IPointerEnterHandler.OnPointerEnter));
                    yield return AccessTools.Method(slot, nameof(IPointerExitHandler.OnPointerExit));
                }
            }

            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                // Only hover callbacks may keep the tooltip open. Game state changes still
                // call the manager's original request method directly.
                return instructions.MethodReplacer(
                    AccessTools.Method(typeof(UI_TooltipManager), nameof(UI_TooltipManager.UpdateTooltip)),
                    AccessTools.Method(typeof(TooltipScrollPatch), nameof(UpdateHoveredTooltip)));
            }
        }

        internal static void Clear()
        {
            _body?.Restore();
            _body = null;
            _wheelTarget = null;
            _holdingTooltip = false;
        }
    }
}
