using System;
using System.Collections.Generic;
using Cosmimera.Lobby;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Cosmimera.Bootstrap.Demo.UI
{
    /// <summary>
    /// Full-screen UI Toolkit controller for the M-key spherical world map, fast travel panel, and custom pin editor.
    /// REQ: docs/design/lobby-meta.md, docs/design/planet-world.md (GD-06).
    /// </summary>
    internal sealed class WorldMapView : IDisposable
    {
        private readonly UIDocument _doc;
        private readonly VisualElement _backdrop;
        private readonly VisualElement _shell;
        private readonly Label _titleLabel;
        private readonly Label _tierBadge;
        private readonly Label _statusLabel;
        private readonly Image _globeImage;
        private readonly Label _legendLabel;
        private readonly Label _hintLabel;
        private readonly ScrollView _sideScroll;
        private readonly Button _closeTopBtn;
        private readonly Button _closeFooterBtn;
        private readonly Button _openQuestsBtn;

        private readonly MenuFocus _focus = new MenuFocus();
        private readonly List<(Button btn, Action onClick)> _focusButtons = new List<(Button, Action)>();

        private float3 _viewDir = new float3(0f, 0f, 1f);
        private bool _dragging;
        private bool _dragMoved;
        private Vector2 _lastPointerPos;

        private Action _onRenderRequested;
        private Action<float3> _onGlobeClicked;
        private Action _onClose;
        private Action _onOpenQuests;
        private Action _onCenterPlayer;

        internal float3 ViewDirection => _viewDir;

        internal WorldMapView(Transform parent = null)
        {
            _doc = UitkRuntimeHost.CreateDocument("WorldMapUI", "UI/WorldMap", 160, parent);
            VisualElement root = _doc.rootVisualElement;
            _backdrop = root.Q<VisualElement>("mapBackdrop");
            _shell = root.Q<VisualElement>("mapShell");
            _titleLabel = root.Q<Label>("mapTitle");
            _tierBadge = root.Q<Label>("mapTierBadge");
            _statusLabel = root.Q<Label>("mapStatusLabel");
            _globeImage = root.Q<Image>("globeImage");
            _legendLabel = root.Q<Label>("mapLegend");
            _hintLabel = root.Q<Label>("mapHint");
            _sideScroll = root.Q<ScrollView>("mapSideScroll");
            _closeTopBtn = root.Q<Button>("mapCloseTopBtn");
            _closeFooterBtn = root.Q<Button>("mapCloseFooterBtn");
            _openQuestsBtn = root.Q<Button>("openQuestsBtn");

            UiProceduralArt.ApplyNineSliceFrame(_shell, washi: false);

            _closeTopBtn.clicked += () => _onClose?.Invoke();
            _closeFooterBtn.clicked += () => _onClose?.Invoke();
            _openQuestsBtn.clicked += () => _onOpenQuests?.Invoke();
            root.Q<Button>("rotLeftBtn").clicked += () => RotateView(0.35f, 0f);
            root.Q<Button>("rotRightBtn").clicked += () => RotateView(-0.35f, 0f);
            root.Q<Button>("rotUpBtn").clicked += () => RotateView(0f, 0.28f);
            root.Q<Button>("rotDownBtn").clicked += () => RotateView(0f, -0.28f);
            root.Q<Button>("centerPlayerBtn").clicked += () => _onCenterPlayer?.Invoke();

            _globeImage.RegisterCallback<PointerDownEvent>(OnGlobePointerDown);
            _globeImage.RegisterCallback<PointerMoveEvent>(OnGlobePointerMove);
            _globeImage.RegisterCallback<PointerUpEvent>(OnGlobePointerUp);
            _globeImage.RegisterCallback<PointerLeaveEvent>(OnGlobePointerLeave);
        }

        internal void ConfigureCallbacks(
            Action onRenderRequested,
            Action<float3> onGlobeClicked,
            Action onCenterPlayer,
            Action onOpenQuests,
            Action onClose)
        {
            _onRenderRequested = onRenderRequested;
            _onGlobeClicked = onGlobeClicked;
            _onCenterPlayer = onCenterPlayer;
            _onOpenQuests = onOpenQuests;
            _onClose = onClose;
        }

        internal void Show() => _backdrop.RemoveFromClassList("hidden");

        internal void SetHeader(
            string title,
            string tierBadge,
            string tierBadgeClass,
            string status,
            string legend,
            string hint,
            string questsBtnLabel,
            string closeBtnLabel)
        {
            _titleLabel.text = title ?? string.Empty;
            _tierBadge.text = tierBadge ?? string.Empty;
            _tierBadge.RemoveFromClassList("badge-ok");
            _tierBadge.RemoveFromClassList("badge-info");
            _tierBadge.RemoveFromClassList("badge-warn");
            _tierBadge.AddToClassList(tierBadgeClass ?? "badge-info");
            _statusLabel.text = status ?? string.Empty;
            _legendLabel.text = legend ?? string.Empty;
            _hintLabel.text = hint ?? string.Empty;
            _openQuestsBtn.text = questsBtnLabel ?? string.Empty;
            _closeFooterBtn.text = closeBtnLabel ?? string.Empty;
            _closeTopBtn.text = closeBtnLabel ?? string.Empty;
        }

        internal void SetViewDirection(float3 dir)
        {
            if (math.all(math.isfinite(dir)) && math.lengthsq(dir) > 1e-8f)
            {
                _viewDir = math.normalize(dir);
            }
        }

        internal void SetGlobeTexture(Texture2D texture)
        {
            _globeImage.image = texture;
            _globeImage.MarkDirtyRepaint();
        }

        internal void BeginSideContent()
        {
            _sideScroll.Clear();
            _focusButtons.Clear();
            _focus.SetCount(0);
        }

        internal void AddSectionTitle(string text)
        {
            var lbl = new Label(text ?? string.Empty);
            lbl.AddToClassList("world-map-section-title");
            _sideScroll.Add(lbl);
        }

        internal void AddCard(
            string title,
            string body,
            bool selected,
            params (string label, Action onClick, bool enabled, bool primary)[] actions)
        {
            var card = new VisualElement();
            card.AddToClassList("world-map-card");
            if (selected)
            {
                card.AddToClassList("world-map-card-selected");
            }

            if (!string.IsNullOrEmpty(title))
            {
                var t = new Label(title);
                t.AddToClassList("world-map-card-title");
                card.Add(t);
            }

            if (!string.IsNullOrEmpty(body))
            {
                var b = new Label(body);
                b.AddToClassList("world-map-card-body");
                card.Add(b);
            }

            if (actions != null && actions.Length > 0)
            {
                var row = new VisualElement();
                row.AddToClassList("world-map-btn-row");
                for (int i = 0; i < actions.Length; i++)
                {
                    (string label, Action onClick, bool enabled, bool primary) a = actions[i];
                    var btn = new Button(() => a.onClick?.Invoke()) { text = a.label };
                    btn.AddToClassList("btn");
                    btn.AddToClassList(a.primary ? "btn-primary" : "btn-secondary");
                    btn.AddToClassList("world-map-inline-btn");
                    btn.SetEnabled(a.enabled);
                    row.Add(btn);
                    if (a.enabled && a.onClick != null)
                    {
                        RegisterFocusable(btn, a.onClick);
                    }
                }
                card.Add(row);
            }

            _sideScroll.Add(card);
        }

        internal void FinalizeSideContent()
        {
            RegisterFocusable(_openQuestsBtn, () => _onOpenQuests?.Invoke());
            RegisterFocusable(_closeFooterBtn, () => _onClose?.Invoke());
            UpdateFocusVisual();
        }

        internal void ReadInput(InputActionMap menuInput)
        {
            if (menuInput == null || _focusButtons.Count == 0)
            {
                return;
            }

            bool prev = menuInput.FindAction("Up")?.WasPressedThisFrame() == true ||
                        menuInput.FindAction("Left")?.WasPressedThisFrame() == true;
            bool next = menuInput.FindAction("Down")?.WasPressedThisFrame() == true ||
                        menuInput.FindAction("Right")?.WasPressedThisFrame() == true;

            if (prev)
            {
                _focus.Move(-1);
                UpdateFocusVisual();
            }
            else if (next)
            {
                _focus.Move(1);
                UpdateFocusVisual();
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

        private void RotateView(float deltaYaw, float deltaPitch)
        {
            _viewDir = WorldMapProjection.RotateViewDirection(_viewDir, deltaYaw, deltaPitch);
            _onRenderRequested?.Invoke();
        }

        private void OnGlobePointerDown(PointerDownEvent evt)
        {
            _dragging = true;
            _dragMoved = false;
            _lastPointerPos = evt.localPosition;
            _globeImage.CapturePointer(evt.pointerId);
        }

        private void OnGlobePointerMove(PointerMoveEvent evt)
        {
            if (!_dragging) return;
            Vector2 pos = evt.localPosition;
            Vector2 delta = pos - _lastPointerPos;
            if (delta.sqrMagnitude > 4f)
            {
                _dragMoved = true;
            }

            _lastPointerPos = pos;
            if (_dragMoved)
            {
                _viewDir = WorldMapProjection.RotateViewDirection(_viewDir, delta.x * 0.01f, delta.y * 0.01f);
                _onRenderRequested?.Invoke();
            }
        }

        private void OnGlobePointerUp(PointerUpEvent evt)
        {
            if (!_dragging) return;
            _dragging = false;
            if (_globeImage.HasPointerCapture(evt.pointerId))
            {
                _globeImage.ReleasePointer(evt.pointerId);
            }

            if (!_dragMoved)
            {
                Rect rect = _globeImage.contentRect;
                float side = Mathf.Min(rect.width, rect.height);
                if (side > 1f)
                {
                    float offsetX = (rect.width - side) * 0.5f;
                    float offsetY = (rect.height - side) * 0.5f;
                    float nx = (((evt.localPosition.x - offsetX) / side) * 2f - 1f) / SphericalWorldMapRenderer.GlobeRadiusNorm;
                    // UI Toolkit Y grows downward; globe north Y grows upward.
                    float ny = (1f - ((evt.localPosition.y - offsetY) / side) * 2f) / SphericalWorldMapRenderer.GlobeRadiusNorm;
                    WorldMapProjection.BuildViewBasis(_viewDir, out float3 east, out float3 north);
                    if (WorldMapProjection.TryUnprojectFromGlobe(nx, ny, _viewDir, east, north, out float3 worldDir))
                    {
                        _onGlobeClicked?.Invoke(worldDir);
                    }
                }
            }
        }

        private void OnGlobePointerLeave(PointerLeaveEvent evt)
        {
            if (_dragging && !_globeImage.HasPointerCapture(evt.pointerId))
            {
                _dragging = false;
            }
        }

        private void RegisterFocusable(Button btn, Action onClick)
        {
            int idx = _focusButtons.Count;
            _focusButtons.Add((btn, onClick));
            _focus.SetCount(_focusButtons.Count);
            btn.RegisterCallback<MouseEnterEvent>(_ =>
            {
                if (_focus.Index >= 0) _focus.Move(idx - _focus.Index);
                UpdateFocusVisual();
            });
        }

        private void UpdateFocusVisual()
        {
            int idx = _focus.Index;
            for (int i = 0; i < _focusButtons.Count; i++)
            {
                if (i == idx)
                {
                    _focusButtons[i].btn.AddToClassList("btn-focused");
                }
                else
                {
                    _focusButtons[i].btn.RemoveFromClassList("btn-focused");
                }
            }
        }

        public void Dispose()
        {
            if (_doc != null && _doc.gameObject != null)
            {
                UnityEngine.Object.Destroy(_doc.gameObject);
            }
        }
    }
}
