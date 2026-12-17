using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Hearthstone_Deck_Tracker.API;
using Hearthstone_Deck_Tracker.Utility.Extensions;
using Hearthstone_Deck_Tracker.Utility.Logging;

namespace ShowPing
{
    internal sealed class OverlayPlacementController : IDisposable
    {
        private readonly NetworkOverlayControl overlay;
        private readonly Action saveSettings;
        private readonly Canvas canvas;
        private readonly Thumb moveThumb = new Thumb();
        private static FieldInfo moveModeField;
        private static bool moveModeFieldResolved;
        private static bool moveModeFieldWarningLogged;
        private ShowPingSettings settings;
        private bool isMoving;
        private bool hasDragged;
        private double dragStartLeft;
        private double dragStartTop;
        private bool lastMoveMode;
        private bool forceMovable;

        public OverlayPlacementController(NetworkOverlayControl overlay, ShowPingSettings settings, Action saveSettings, Canvas canvas)
        {
            this.overlay = overlay;
            this.settings = settings;
            this.saveSettings = saveSettings;
            this.canvas = canvas;

            moveThumb.Cursor = Cursors.SizeAll;
            moveThumb.Opacity = 0.01;
            moveThumb.Background = Brushes.Transparent;
            moveThumb.Visibility = Visibility.Collapsed;
            moveThumb.DragStarted += MoveThumb_DragStarted;
            moveThumb.DragDelta += MoveThumb_DragDelta;
            moveThumb.DragCompleted += MoveThumb_DragCompleted;
            moveThumb.Loaded += MoveThumb_Loaded;
            OverlayExtensions.SetIsOverlayHitTestVisible(moveThumb, false);

            if (canvas != null && !canvas.Children.Contains(moveThumb))
            {
                canvas.Children.Add(moveThumb);
                Panel.SetZIndex(moveThumb, 1001);
            }
        }

        public bool IsMoving => isMoving;

        public bool ForceMovable
        {
            get => forceMovable;
            set
            {
                if (forceMovable == value)
                    return;

                forceMovable = value;
                UpdateGrip();
            }
        }

        public void UpdateSettings(ShowPingSettings nextSettings)
        {
            settings = nextSettings;
        }

        public void Dispose()
        {
            SetMoveMode(false);
            moveThumb.Loaded -= MoveThumb_Loaded;
            moveThumb.DragStarted -= MoveThumb_DragStarted;
            moveThumb.DragDelta -= MoveThumb_DragDelta;
            moveThumb.DragCompleted -= MoveThumb_DragCompleted;
            if (canvas != null && canvas.Children.Contains(moveThumb))
                canvas.Children.Remove(moveThumb);
        }

        public void UpdateGrip()
        {
            var moveMode = overlay.Visibility == Visibility.Visible
                && (forceMovable || !settings.PinNetworkOverlayPosition || IsHdtMoveModeActive());
            if (moveMode != lastMoveMode)
            {
                SetMoveMode(moveMode);
                lastMoveMode = moveMode;
            }

            if (!moveMode)
                return;

            moveThumb.Width = GetElementWidth(overlay);
            moveThumb.Height = GetElementHeight(overlay);
            Canvas.SetLeft(moveThumb, Canvas.GetLeft(overlay));
            Canvas.SetTop(moveThumb, Canvas.GetTop(overlay));
        }

        private void SetMoveMode(bool enabled)
        {
            moveThumb.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
            OverlayExtensions.SetIsOverlayHitTestVisible(moveThumb, enabled && moveThumb.IsLoaded);
        }

        private void MoveThumb_Loaded(object sender, RoutedEventArgs e)
        {
            SetMoveMode(lastMoveMode);
        }

        private void MoveThumb_DragStarted(object sender, DragStartedEventArgs e)
        {
            isMoving = true;
            hasDragged = false;
            dragStartLeft = Canvas.GetLeft(overlay);
            dragStartTop = Canvas.GetTop(overlay);
        }

        private void MoveThumb_DragDelta(object sender, DragDeltaEventArgs e)
        {
            if (e.HorizontalChange == 0 && e.VerticalChange == 0)
                return;

            var left = Canvas.GetLeft(overlay);
            var top = Canvas.GetTop(overlay);
            if (double.IsNaN(left))
                left = 0;
            if (double.IsNaN(top))
                top = 0;

            if (SetPosition(left + e.HorizontalChange, top + e.VerticalChange))
                hasDragged = true;
        }

        private void MoveThumb_DragCompleted(object sender, DragCompletedEventArgs e)
        {
            isMoving = false;
            if (e.Canceled)
            {
                if (hasDragged && !double.IsNaN(dragStartLeft) && !double.IsNaN(dragStartTop))
                    SetPosition(dragStartLeft, dragStartTop);
                hasDragged = false;
                return;
            }

            if (!hasDragged)
                return;

            hasDragged = false;
            var finalLeft = Canvas.GetLeft(overlay);
            var finalTop = Canvas.GetTop(overlay);
            if (double.IsNaN(finalLeft) || double.IsNaN(finalTop))
                return;

            settings.NetworkOverlayLeft = finalLeft;
            settings.NetworkOverlayTop = finalTop;
            settings.PositionCanvasWidth = canvas.ActualWidth;
            settings.PositionCanvasHeight = canvas.ActualHeight;
            settings.NetworkOverlayManualPosition = true;
            saveSettings();
        }

        private bool SetPosition(double left, double top)
        {
            if (canvas == null)
                return false;

            var canvasWidth = canvas.ActualWidth;
            var canvasHeight = canvas.ActualHeight;
            if (canvasWidth <= 0 || canvasHeight <= 0)
                return false;

            var maxLeft = Math.Max(0, canvasWidth - GetElementWidth(overlay));
            var maxTop = Math.Max(0, canvasHeight - GetElementHeight(overlay));
            left = Math.Max(0, Math.Min(maxLeft, left));
            top = Math.Max(0, Math.Min(maxTop, top));

            var previousLeft = Canvas.GetLeft(overlay);
            var previousTop = Canvas.GetTop(overlay);
            var changed = double.IsNaN(previousLeft)
                || double.IsNaN(previousTop)
                || Math.Abs(left - previousLeft) > 0.01
                || Math.Abs(top - previousTop) > 0.01;

            Canvas.SetLeft(overlay, left);
            Canvas.SetTop(overlay, top);
            Canvas.SetLeft(moveThumb, left);
            Canvas.SetTop(moveThumb, top);
            return changed;
        }

        private static bool IsHdtMoveModeActive()
        {
            var window = Core.OverlayWindow;
            if (window == null)
                return false;

            try
            {
                if (!moveModeFieldResolved)
                {
                    moveModeField = window.GetType().GetField("_uiMovable", BindingFlags.Instance | BindingFlags.NonPublic);
                    moveModeFieldResolved = true;
                    if (moveModeField == null && !moveModeFieldWarningLogged)
                    {
                        Log.Info("ShowPing overlay movement unavailable: HDT move-mode field not found.");
                        moveModeFieldWarningLogged = true;
                    }
                }

                if (moveModeField == null)
                    return false;

                return moveModeField.GetValue(window) is bool value && value;
            }
            catch (Exception ex)
            {
                if (!moveModeFieldWarningLogged)
                {
                    Log.Info("ShowPing overlay movement unavailable: " + ex.Message);
                    moveModeFieldWarningLogged = true;
                }
                return false;
            }
        }

        private static double GetElementWidth(FrameworkElement element)
        {
            if (element.ActualWidth > 0)
                return element.ActualWidth;
            if (!double.IsNaN(element.Width) && element.Width > 0)
                return element.Width;
            return Math.Max(0, element.MinWidth);
        }

        private static double GetElementHeight(FrameworkElement element)
        {
            if (element.ActualHeight > 0)
                return element.ActualHeight;
            if (!double.IsNaN(element.Height) && element.Height > 0)
                return element.Height;
            return Math.Max(0, element.MinHeight);
        }

    }
}
