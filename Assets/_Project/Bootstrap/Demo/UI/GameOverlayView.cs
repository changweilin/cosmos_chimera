using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Cosmimera.Bootstrap.Demo.UI
{
    /// <summary>
    /// UI Toolkit controller for full-screen modal overlays (Results, Star Select, Quick Menu, Star Portal).
    /// Supports mouse/touch as well as MenuFocus-driven keyboard/gamepad navigation.
    /// </summary>
    internal sealed class GameOverlayView : IDisposable
    {
        internal readonly struct ShowcaseSlotLabel
        {
            internal ShowcaseSlotLabel(string title, string subtitle)
            {
                Title = title ?? string.Empty;
                Subtitle = subtitle ?? string.Empty;
            }

            internal string Title { get; }
            internal string Subtitle { get; }
        }

        private static readonly string[] NavigationActions = { "Up", "Down", "Left", "Right" };

        private readonly UIDocument _doc;
        private readonly VisualElement _backdrop;
        private readonly VisualElement _shell;
        private readonly Label _titleLabel;
        private readonly Button _headerActionBtn;
        private readonly VisualElement _tabBar;
        private readonly Label _subtitleLabel;
        private readonly ScrollView _bodyScroll;
        private readonly VisualElement _footer;

        private readonly MenuFocus _focus = new MenuFocus();
        private readonly List<(Button btn, Action onClick, bool inBody)> _focusButtons =
            new List<(Button, Action, bool)>();
        private int _editingFocusCount;
        private bool _scrollToFocus;

        internal GameOverlayView(Transform parent = null)
        {
            _doc = UitkRuntimeHost.CreateDocument("GameOverlayUI", "UI/GameOverlay", 150, parent);
            VisualElement root = _doc.rootVisualElement;
            _backdrop = root.Q<VisualElement>("backdrop");
            _shell = root.Q<VisualElement>("shell");
            _titleLabel = root.Q<Label>("titleLabel");
            _headerActionBtn = root.Q<Button>("headerActionBtn");
            _tabBar = root.Q<VisualElement>("tabBar");
            _subtitleLabel = root.Q<Label>("subtitleLabel");
            _bodyScroll = root.Q<ScrollView>("bodyScroll");
            _footer = root.Q<VisualElement>("footer");

            UiProceduralArt.ApplyNineSliceFrame(_shell, washi: false);
        }

        internal bool IsVisible => _backdrop != null && !_backdrop.ClassListContains("hidden");
        internal bool EditingText => _editingFocusCount > 0;

        internal void Hide()
        {
            _backdrop.AddToClassList("hidden");
            _editingFocusCount = 0;
        }

        internal void Show(string title, string subtitle = null, string headerActionLabel = null, Action onHeaderAction = null)
        {
            _backdrop.RemoveFromClassList("hidden");
            _shell?.RemoveFromClassList("overlay-shell-showcase");
            _titleLabel.text = title ?? string.Empty;
            _editingFocusCount = 0;
            _focusButtons.Clear();
            _focus.SetCount(0);

            if (string.IsNullOrEmpty(subtitle))
            {
                _subtitleLabel.AddToClassList("hidden");
            }
            else
            {
                _subtitleLabel.text = subtitle;
                _subtitleLabel.RemoveFromClassList("hidden");
            }

            if (_tabBar != null)
            {
                _tabBar.Clear();
                _tabBar.AddToClassList("hidden");
            }

            _headerActionBtn.clickable = null;
            if (string.IsNullOrEmpty(headerActionLabel))
            {
                _headerActionBtn.AddToClassList("hidden");
            }
            else
            {
                _headerActionBtn.text = headerActionLabel;
                _headerActionBtn.RemoveFromClassList("hidden");
                _headerActionBtn.clicked += () => onHeaderAction?.Invoke();
                RegisterFocusableButton(_headerActionBtn, onHeaderAction, inBody: false);
            }

            _bodyScroll.Clear();
            _footer.Clear();
            _footer.AddToClassList("hidden");
        }

        /// <summary>Displays a horizontal tab bar at the top of the overlay.</summary>
        internal void SetTabs(params (string label, bool active, Action onClick)[] tabs)
        {
            if (_tabBar == null) return;
            _tabBar.Clear();
            if (tabs == null || tabs.Length == 0)
            {
                _tabBar.AddToClassList("hidden");
                return;
            }

            _tabBar.RemoveFromClassList("hidden");
            for (int i = 0; i < tabs.Length; i++)
            {
                (string label, bool active, Action onClick) t = tabs[i];
                var btn = new Button(() => t.onClick?.Invoke()) { text = t.label };
                btn.AddToClassList("overlay-tab-btn");
                if (t.active)
                {
                    btn.AddToClassList("overlay-tab-btn-active");
                }
                _tabBar.Add(btn);
                RegisterFocusableButton(btn, t.onClick, inBody: false);
            }
        }

        internal void ReadInput(InputActionMap menuInput)
        {
            if (!IsVisible || menuInput == null || _focusButtons.Count == 0)
            {
                return;
            }

            if (EditingText)
            {
                bool padNavigation = false;
                for (int i = 0; i < NavigationActions.Length; i++)
                {
                    InputAction action = menuInput.FindAction(NavigationActions[i]);
                    padNavigation |= action != null && action.WasPressedThisFrame() && action.activeControl?.device is Gamepad;
                }
                if (!padNavigation)
                {
                    if (menuInput.FindAction("Submit")?.WasPressedThisFrame() == true)
                    {
                        BlurTextInputs(_bodyScroll);
                        _editingFocusCount = 0;
                    }
                    return;
                }
            }

            bool prev = menuInput.FindAction("Up")?.WasPressedThisFrame() == true ||
                        menuInput.FindAction("Left")?.WasPressedThisFrame() == true;
            bool next = menuInput.FindAction("Down")?.WasPressedThisFrame() == true ||
                        menuInput.FindAction("Right")?.WasPressedThisFrame() == true;

            if (prev)
            {
                _focus.Move(-1);
                _scrollToFocus = true;
                UpdateFocusHighlight();
            }
            else if (next)
            {
                _focus.Move(1);
                _scrollToFocus = true;
                UpdateFocusHighlight();
            }

            if (menuInput.FindAction("Submit")?.WasPressedThisFrame() == true)
            {
                int idx = _focus.Index;
                if (idx >= 0 && idx < _focusButtons.Count)
                {
                    _focusButtons[idx].onClick?.Invoke();
                }
            }
        }

        internal void AddCard(string heading, string body, string buttonLabel = null, Action onClick = null, bool primary = true)
        {
            var card = new VisualElement();
            card.AddToClassList("card");
            if (!string.IsNullOrEmpty(heading))
            {
                var h = new Label(heading);
                h.AddToClassList("card-title");
                card.Add(h);
            }
            if (!string.IsNullOrEmpty(body))
            {
                var b = new Label(body);
                b.AddToClassList("body-text");
                card.Add(b);
            }
            if (!string.IsNullOrEmpty(buttonLabel))
            {
                var btn = new Button(() => onClick?.Invoke()) { text = buttonLabel };
                btn.AddToClassList("btn");
                btn.AddToClassList(primary ? "btn-primary" : "btn-accent");
                card.Add(btn);
                RegisterFocusableButton(btn, onClick, inBody: true);
            }
            _bodyScroll.Add(card);
        }


        internal void AddCardWithImage(string heading, string body, Texture2D portrait, string buttonLabel = null,
            Action onClick = null, bool primary = true, bool enabled = true)
        {
            var card = new VisualElement();
            card.AddToClassList("card");
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            if (portrait != null)
            {
                var img = new Image { image = portrait, scaleMode = ScaleMode.ScaleToFit };
                img.style.width = 72f;
                img.style.height = 72f;
                img.style.marginRight = 12f;
                row.Add(img);
            }
            var textCol = new VisualElement();
            textCol.style.flexGrow = 1f;
            if (!string.IsNullOrEmpty(heading))
            {
                var h = new Label(heading);
                h.AddToClassList("card-title");
                h.AddToClassList("heading-lg");
                textCol.Add(h);
            }
            if (!string.IsNullOrEmpty(body))
            {
                var b = new Label(body);
                b.AddToClassList("body-text");
                textCol.Add(b);
            }
            row.Add(textCol);
            card.Add(row);

            if (!string.IsNullOrEmpty(buttonLabel))
            {
                var btn = new Button(() => onClick?.Invoke()) { text = buttonLabel };
                btn.AddToClassList("btn");
                btn.AddToClassList(primary ? "btn-primary" : "btn-accent");
                btn.style.marginTop = 8f;
                btn.SetEnabled(enabled);
                card.Add(btn);
                if (enabled) RegisterFocusableButton(btn, onClick, inBody: true);
            }
            _bodyScroll.Add(card);
        }


        internal void AddActionCard(string heading, string body, params (string label, Action onClick, bool enabled, bool primary)[] actions)
        {
            AddActionCardWithBadge(heading, body, icon: null, badgeText: null, badgeClass: null, actions);
        }

        internal void AddActionCardWithBadge(
            string heading,
            string body,
            Texture2D icon,
            string badgeText,
            string badgeClass,
            params (string label, Action onClick, bool enabled, bool primary)[] actions)
        {
            var card = new VisualElement();
            card.AddToClassList("card");
            if (!string.IsNullOrEmpty(heading) || icon != null || !string.IsNullOrEmpty(badgeText))
            {
                var hdr = new VisualElement();
                hdr.AddToClassList("ui-badge-row");
                hdr.style.marginBottom = 4f;
                if (icon != null)
                {
                    hdr.Add(UiProceduralArt.CreateIcon(icon, 20f));
                }
                if (!string.IsNullOrEmpty(heading))
                {
                    var h = new Label(heading);
                    h.AddToClassList("heading-lg");
                    h.style.marginTop = 0f;
                    h.style.marginBottom = 0f;
                    h.style.flexGrow = 1f;
                    hdr.Add(h);
                }
                if (!string.IsNullOrEmpty(badgeText))
                {
                    var badge = new Label(badgeText);
                    badge.AddToClassList("badge");
                    badge.AddToClassList(string.IsNullOrEmpty(badgeClass) ? "badge-info" : badgeClass);
                    badge.style.marginRight = 0f;
                    hdr.Add(badge);
                }
                card.Add(hdr);
            }
            if (!string.IsNullOrEmpty(body))
            {
                var b = new Label(body);
                b.AddToClassList("body-text");
                card.Add(b);
            }
            AddActionButtonsRow(card, actions);
            _bodyScroll.Add(card);
        }


        internal void AddRichPlanetCard(
            string heading,
            string body,
            Texture2D globe,
            string badgeText,
            string badgeClass,
            IReadOnlyList<(Color color, float fraction)> barSegments,
            params (string label, Action onClick, bool enabled, bool primary)[] actions)
        {
            var card = new VisualElement();
            card.AddToClassList("card");

            var row = new VisualElement();
            row.AddToClassList("overlay-planet-row");

            if (globe != null)
            {
                var medallion = new VisualElement();
                medallion.AddToClassList("overlay-planet-medallion");
                medallion.pickingMode = PickingMode.Ignore;
                medallion.style.backgroundImage = new StyleBackground(globe);
                row.Add(medallion);
            }

            var content = new VisualElement();
            content.style.flexGrow = 1f;
            content.style.flexShrink = 1f;

            if (!string.IsNullOrEmpty(heading) || !string.IsNullOrEmpty(badgeText))
            {
                var hdr = new VisualElement();
                hdr.AddToClassList("ui-badge-row");
                hdr.style.marginBottom = 4f;
                if (!string.IsNullOrEmpty(heading))
                {
                    var h = new Label(heading);
                    h.AddToClassList("heading-lg");
                    h.style.marginTop = 0f;
                    h.style.marginBottom = 0f;
                    h.style.flexGrow = 1f;
                    hdr.Add(h);
                }
                if (!string.IsNullOrEmpty(badgeText))
                {
                    var badge = new Label(badgeText);
                    badge.AddToClassList("badge");
                    badge.AddToClassList(string.IsNullOrEmpty(badgeClass) ? "badge-info" : badgeClass);
                    badge.style.marginRight = 0f;
                    hdr.Add(badge);
                }
                content.Add(hdr);
            }

            if (barSegments != null && barSegments.Count > 0)
            {
                var bar = new VisualElement();
                bar.AddToClassList("overlay-elem-bar");
                for (int i = 0; i < barSegments.Count; i++)
                {
                    var segData = barSegments[i];
                    if (segData.fraction <= 0f) continue;
                    var seg = new VisualElement();
                    seg.AddToClassList("overlay-elem-seg");
                    seg.style.width = Length.Percent(Mathf.Clamp01(segData.fraction) * 100f);
                    seg.style.backgroundColor = segData.color;
                    UiProceduralArt.ApplyBarSheen(seg);
                    bar.Add(seg);
                }
                content.Add(bar);
            }

            if (!string.IsNullOrEmpty(body))
            {
                var b = new Label(body);
                b.AddToClassList("body-text");
                content.Add(b);
            }

            AddActionButtonsRow(content, actions);
            row.Add(content);
            card.Add(row);
            _bodyScroll.Add(card);
        }


        private void AddActionButtonsRow(VisualElement parent, (string label, Action onClick, bool enabled, bool primary)[] actions)
        {
            if (actions == null || actions.Length == 0) return;
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.flexWrap = Wrap.Wrap;
            row.style.marginTop = 8f;
            for (int i = 0; i < actions.Length; i++)
            {
                (string label, Action onClick, bool enabled, bool primary) act = actions[i];
                var btn = new Button(() => act.onClick?.Invoke()) { text = act.label };
                btn.AddToClassList("btn");
                btn.AddToClassList(act.primary ? "btn-primary" : "btn-accent");
                btn.style.marginRight = 8f;
                btn.SetEnabled(act.enabled);
                row.Add(btn);
                if (act.enabled) RegisterFocusableButton(btn, act.onClick, inBody: true);
            }
            parent.Add(row);
        }

        internal void AddSeedInputCard(
            string heading,
            string body,
            string seedValue,
            Action<string> onSeedChanged,
            string cyclePlanetLabel,
            Action onCyclePlanet,
            string launchLabel,
            Action onLaunch)
        {
            var card = new VisualElement();
            card.AddToClassList("card-accent");
            if (!string.IsNullOrEmpty(heading))
            {
                var h = new Label(heading);
                h.AddToClassList("heading-lg");
                card.Add(h);
            }
            if (!string.IsNullOrEmpty(body))
            {
                var b = new Label(body);
                b.AddToClassList("body-text");
                card.Add(b);
            }
            var tf = new TextField { value = seedValue ?? string.Empty };
            tf.AddToClassList("text-input");
            tf.RegisterValueChangedCallback(evt => onSeedChanged?.Invoke(evt.newValue));
            tf.RegisterCallback<FocusInEvent>(_ => _editingFocusCount++);
            tf.RegisterCallback<FocusOutEvent>(_ => _editingFocusCount = Math.Max(0, _editingFocusCount - 1));
            card.Add(tf);

            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.flexWrap = Wrap.Wrap;
            var cycleBtn = new Button(() => onCyclePlanet?.Invoke()) { text = cyclePlanetLabel };
            cycleBtn.AddToClassList("btn");
            cycleBtn.style.marginRight = 8f;
            row.Add(cycleBtn);
            RegisterFocusableButton(cycleBtn, onCyclePlanet, inBody: true);

            var launchBtn = new Button(() => onLaunch?.Invoke()) { text = launchLabel };
            launchBtn.AddToClassList("btn");
            launchBtn.AddToClassList("btn-primary");
            row.Add(launchBtn);
            RegisterFocusableButton(launchBtn, onLaunch, inBody: true);

            card.Add(row);
            _bodyScroll.Add(card);
        }


        /// <summary>
        /// Renders a Pokémon-style interactive 3D showcase viewport paired with clickable nameplate buttons,
        /// turntable controls, and a Washi dialogue box with explicit confirmation choices.
        /// </summary>
        internal void AddShowcaseStage(
            ModelShowcaseStage stage,
            IReadOnlyList<ShowcaseSlotLabel> slots,
            int selectedIndex,
            Action<int> onSelectSlot,
            string dialogueSpeaker,
            string dialogueBody,
            Texture speakerPortrait,
            params (string label, Action onClick, bool enabled, bool primary)[] confirmChoices)
        {
            if (stage == null) return;
            _shell?.AddToClassList("overlay-shell-showcase");

            var viewport = new Image
            {
                image = stage.Texture,
                scaleMode = ScaleMode.ScaleToFit,
            };
            viewport.AddToClassList("overlay-showcase-viewport");

            bool draggingRotate = false;
            float lastDragX = 0f;
            viewport.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button == 1 || evt.button == 2)
                {
                    draggingRotate = true;
                    lastDragX = evt.localPosition.x;
                    viewport.CapturePointer(evt.pointerId);
                    return;
                }

                if (evt.button != 0) return;
                if (TryViewportUv(viewport, evt.localPosition, out float u, out float v))
                {
                    int hit = stage.PickSlotAtViewport(u, v);
                    if (hit >= 0)
                    {
                        stage.SelectIndex(hit);
                        onSelectSlot?.Invoke(hit);
                        return;
                    }
                }
                draggingRotate = true;
                lastDragX = evt.localPosition.x;
                viewport.CapturePointer(evt.pointerId);
            });
            viewport.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (draggingRotate)
                {
                    float dx = evt.localPosition.x - lastDragX;
                    lastDragX = evt.localPosition.x;
                    stage.RotateSelected(-dx * 0.65f);
                    return;
                }

                if (TryViewportUv(viewport, evt.localPosition, out float u, out float v))
                {
                    stage.SetHoveredIndex(stage.PickSlotAtViewport(u, v));
                }
            });
            viewport.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (draggingRotate)
                {
                    draggingRotate = false;
                    if (viewport.HasPointerCapture(evt.pointerId))
                    {
                        viewport.ReleasePointer(evt.pointerId);
                    }
                }
            });
            viewport.RegisterCallback<PointerLeaveEvent>(_ => stage.SetHoveredIndex(-1));
            _bodyScroll.Add(viewport);

            if (slots != null && slots.Count > 0)
            {
                var slotRow = new VisualElement();
                slotRow.AddToClassList("overlay-showcase-slots");

                var rotLeft = new Button(() => stage.RotateSelected(-30f)) { text = "◀ 旋轉" };
                rotLeft.AddToClassList("btn");
                rotLeft.AddToClassList("overlay-showcase-rotate-btn");
                slotRow.Add(rotLeft);
                RegisterFocusableButton(rotLeft, () => stage.RotateSelected(-30f), inBody: true);

                for (int i = 0; i < slots.Count; i++)
                {
                    int idx = i;
                    bool isSel = idx == selectedIndex;
                    string text = string.IsNullOrEmpty(slots[i].Subtitle)
                        ? slots[i].Title
                        : $"{slots[i].Title}\n({slots[i].Subtitle})";
                    var btn = new Button(() =>
                    {
                        stage.SelectIndex(idx);
                        onSelectSlot?.Invoke(idx);
                    })
                    {
                        text = isSel ? "★ " + text : text,
                    };
                    btn.AddToClassList("btn");
                    btn.AddToClassList("overlay-showcase-slot-btn");
                    btn.AddToClassList(isSel ? "btn-accent" : "btn-primary");
                    slotRow.Add(btn);
                    RegisterFocusableButton(btn, () =>
                    {
                        stage.SelectIndex(idx);
                        onSelectSlot?.Invoke(idx);
                    }, inBody: true);
                }

                var rotRight = new Button(() => stage.RotateSelected(30f)) { text = "旋轉 ▶" };
                rotRight.AddToClassList("btn");
                rotRight.AddToClassList("overlay-showcase-rotate-btn");
                slotRow.Add(rotRight);
                RegisterFocusableButton(rotRight, () => stage.RotateSelected(30f), inBody: true);

                _bodyScroll.Add(slotRow);
            }

            AddChoiceDialog(dialogueSpeaker, dialogueBody, speakerPortrait, confirmChoices);
        }

        private static bool TryViewportUv(Image viewport, Vector2 localPos, out float u, out float v)
        {
            float w = viewport.contentRect.width;
            float h = viewport.contentRect.height;
            if (w <= 1f || h <= 1f)
            {
                u = 0.5f;
                v = 0.5f;
                return false;
            }

            if (viewport.image != null && viewport.image.width > 0 && viewport.image.height > 0)
            {
                float imgAspect = viewport.image.width / (float)viewport.image.height;
                float rectAspect = w / h;
                float drawW = w;
                float drawH = h;
                float offX = 0f;
                float offY = 0f;
                if (rectAspect > imgAspect)
                {
                    drawW = h * imgAspect;
                    offX = (w - drawW) * 0.5f;
                }
                else
                {
                    drawH = w / imgAspect;
                    offY = (h - drawH) * 0.5f;
                }

                u = (localPos.x - offX) / Mathf.Max(1f, drawW);
                // UI Toolkit local Y runs top-to-bottom; Camera viewport V runs bottom-to-top.
                v = 1f - ((localPos.y - offY) / Mathf.Max(1f, drawH));
                return u >= 0f && u <= 1f && v >= 0f && v <= 1f;
            }

            u = localPos.x / w;
            v = 1f - (localPos.y / h);
            return true;
        }

        /// <summary>Adds a Washi-styled dialogue box displaying speaker nameplate, portrait, and dialogue copy.</summary>
        internal void AddDialogueBox(string speaker, string body, Texture portrait = null)
        {
            AddChoiceDialog(speaker, body, portrait);
        }

        /// <summary>Adds an explicit Washi-styled dialogue box with optional portrait and choice buttons.</summary>
        internal void AddChoiceDialog(
            string speaker,
            string body,
            Texture visual = null,
            params (string label, Action onClick, bool enabled, bool primary)[] choices)
        {
            var box = new VisualElement();
            box.AddToClassList("overlay-dialogue-box");
            UiProceduralArt.ApplyNineSliceFrame(box, washi: true);

            var row = new VisualElement();
            row.AddToClassList("overlay-dialogue-row");
            if (visual != null)
            {
                var img = new Image { image = visual, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                img.AddToClassList("overlay-dialogue-portrait");
                row.Add(img);
            }

            var textCol = new VisualElement();
            textCol.style.flexGrow = 1f;
            textCol.style.flexShrink = 1f;
            if (!string.IsNullOrEmpty(speaker))
            {
                var sp = new Label(speaker);
                sp.AddToClassList("overlay-dialogue-speaker");
                textCol.Add(sp);
            }
            if (!string.IsNullOrEmpty(body))
            {
                var bd = new Label(body);
                bd.AddToClassList("overlay-dialogue-body");
                textCol.Add(bd);
            }
            row.Add(textCol);
            box.Add(row);

            AddActionButtonsRow(box, choices);
            _bodyScroll.Add(box);
        }

        /// <summary>Adds an action card featuring a visual thumbnail, optional badge, and action buttons.</summary>
        internal void AddVisualActionCard(
            string heading,
            string body,
            Texture thumbnail,
            string badgeText = null,
            string badgeClass = null,
            params (string label, Action onClick, bool enabled, bool primary)[] actions)
        {
            var card = new VisualElement();
            card.AddToClassList("card");

            var row = new VisualElement();
            row.AddToClassList("overlay-visual-card-row");
            if (thumbnail != null)
            {
                var img = new Image { image = thumbnail, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                img.AddToClassList("overlay-visual-thumb");
                row.Add(img);
            }

            var content = new VisualElement();
            content.style.flexGrow = 1f;
            content.style.flexShrink = 1f;

            if (!string.IsNullOrEmpty(heading) || !string.IsNullOrEmpty(badgeText))
            {
                var hdr = new VisualElement();
                hdr.AddToClassList("ui-badge-row");
                hdr.style.marginBottom = 4f;
                if (!string.IsNullOrEmpty(heading))
                {
                    var h = new Label(heading);
                    h.AddToClassList("heading-lg");
                    h.style.marginTop = 0f;
                    h.style.marginBottom = 0f;
                    h.style.flexGrow = 1f;
                    hdr.Add(h);
                }
                if (!string.IsNullOrEmpty(badgeText))
                {
                    var badge = new Label(badgeText);
                    badge.AddToClassList("badge");
                    badge.AddToClassList(string.IsNullOrEmpty(badgeClass) ? "badge-info" : badgeClass);
                    badge.style.marginRight = 0f;
                    hdr.Add(badge);
                }
                content.Add(hdr);
            }

            if (!string.IsNullOrEmpty(body))
            {
                var b = new Label(body);
                b.AddToClassList("body-text");
                content.Add(b);
            }

            AddActionButtonsRow(content, actions);
            row.Add(content);
            card.Add(row);
            _bodyScroll.Add(card);
        }

        internal void AddFooterButton(string label, Action onClick, bool primary = false)
        {
            _footer.RemoveFromClassList("hidden");
            var btn = new Button(() => onClick?.Invoke()) { text = label };
            btn.AddToClassList("btn");
            btn.AddToClassList("overlay-footer-btn");
            if (primary) btn.AddToClassList("btn-primary");
            _footer.Add(btn);
            RegisterFocusableButton(btn, onClick, inBody: false);
        }

        private void RegisterFocusableButton(Button btn, Action onClick, bool inBody)
        {
            _focusButtons.Add((btn, onClick, inBody));
            _focus.SetCount(_focusButtons.Count);
            UpdateFocusHighlight();
        }

        private void UpdateFocusHighlight()
        {
            for (int i = 0; i < _focusButtons.Count; i++)
            {
                Button btn = _focusButtons[i].btn;
                if (i == _focus.Index)
                {
                    btn.AddToClassList("btn-focused");
                    if (_scrollToFocus && _focusButtons[i].inBody && _bodyScroll != null)
                    {
                        _bodyScroll.ScrollTo(btn);
                    }
                }
                else
                {
                    btn.RemoveFromClassList("btn-focused");
                }
            }
            _scrollToFocus = false;
        }

        private static void BlurTextInputs(VisualElement root)
        {
            if (root == null) return;
            root.Query<TextField>().ForEach(tf => tf.Blur());
        }

        public void Dispose()
        {
            UitkRuntimeHost.DestroyDocument(_doc);
        }
    }
}
