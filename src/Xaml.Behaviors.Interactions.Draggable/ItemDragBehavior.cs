// Copyright (c) Wiesław Šoltés. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for details.
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Xaml.Interactivity;

namespace Avalonia.Xaml.Interactions.Draggable;

/// <summary>
/// Allows dragging items within an <see cref="ItemsControl"/>.
/// </summary>
public class ItemDragBehavior : StyledElementBehavior<Control>
{
    private bool _enableDrag;
    private bool _dragStarted;
    private Point _start;
    private int _draggedIndex;
    private int _targetIndex;
    private ItemsControl? _itemsControl;
    private Control? _draggedContainer;
    private bool _captured;
    private IPointer? _pointer;

    private EventHandler<PointerPressedEventArgs>? _pressedHandler;
    private EventHandler<PointerReleasedEventArgs>? _releasedHandler;
    private EventHandler<PointerEventArgs>? _movedHandler;
    private EventHandler<PointerCaptureLostEventArgs>? _captureLostHandler;

    /// <summary>
    /// Identifies the <see cref="Orientation"/> avalonia property.
    /// </summary>
    public static readonly StyledProperty<Orientation> OrientationProperty =
        AvaloniaProperty.Register<ItemDragBehavior, Orientation>(nameof(Orientation));

    /// <summary>
    /// Identifies the <see cref="HorizontalDragThreshold"/> avalonia property.
    /// </summary>
    public static readonly StyledProperty<double> HorizontalDragThresholdProperty =
        AvaloniaProperty.Register<ItemDragBehavior, double>(nameof(HorizontalDragThreshold), 3);

    /// <summary>
    /// Identifies the <see cref="VerticalDragThreshold"/> avalonia property.
    /// </summary>
    public static readonly StyledProperty<double> VerticalDragThresholdProperty =
        AvaloniaProperty.Register<ItemDragBehavior, double>(nameof(VerticalDragThreshold), 3);

    /// <summary>
    /// Gets or sets the orientation of the drag operation.
    /// </summary>
    public Orientation Orientation
    {
        get => GetValue(OrientationProperty);
        set => SetValue(OrientationProperty, value);
    }

    /// <summary>
    /// Gets or sets the horizontal drag threshold in pixels.
    /// </summary>
    public double HorizontalDragThreshold
    {
        get => GetValue(HorizontalDragThresholdProperty);
        set => SetValue(HorizontalDragThresholdProperty, value);
    }

    /// <summary>
    /// Gets or sets the vertical drag threshold in pixels.
    /// </summary>
    public double VerticalDragThreshold
    {
        get => GetValue(VerticalDragThresholdProperty);
        set => SetValue(VerticalDragThresholdProperty, value);
    }

    /// <inheritdoc />
    protected override void OnAttached()
    {
        base.OnAttached();
        
        _pressedHandler = (s, e) => PointerPressed(s, e);
        _releasedHandler = (s, e) => PointerReleased(s, e);
        _movedHandler = (s, e) => PointerMoved(s, e);
        _captureLostHandler = (s, e) => PointerCaptureLost(s, e);

        System.Diagnostics.Debug.WriteLine($"[ItemDragBehavior] OnAttached to {AssociatedObject?.GetType().Name} (Behavior: {GetHashCode()}, Object: {AssociatedObject?.GetHashCode()})");
        RegisterHandlers();
    }

    /// <inheritdoc />
    protected override void OnDetaching()
    {
        System.Diagnostics.Debug.WriteLine($"[ItemDragBehavior] OnDetaching from {AssociatedObject?.GetType().Name} (Behavior: {GetHashCode()}, Object: {AssociatedObject?.GetHashCode()})");
        UnregisterHandlers();
        base.OnDetaching();
    }

    protected override void OnAttachedToVisualTree()
    {
        System.Diagnostics.Debug.WriteLine($"[ItemDragBehavior] OnAttachedToVisualTree (Behavior: {GetHashCode()}, Object: {AssociatedObject?.GetHashCode()})");
        RegisterHandlers();
    }

    protected override void OnDetachedFromVisualTree()
    {
        System.Diagnostics.Debug.WriteLine($"[ItemDragBehavior] OnDetachedFromVisualTree (Behavior: {GetHashCode()}, Object: {AssociatedObject?.GetHashCode()})");
        UnregisterHandlers();
    }

    private void RegisterHandlers()
    {
        if (AssociatedObject is not null && _pressedHandler is not null)
        {
            AssociatedObject.RemoveHandler(InputElement.PointerPressedEvent, _pressedHandler);
            AssociatedObject.AddHandler(InputElement.PointerPressedEvent, _pressedHandler, RoutingStrategies.Tunnel);
            
            AssociatedObject.RemoveHandler(InputElement.PointerReleasedEvent, _releasedHandler!);
            AssociatedObject.AddHandler(InputElement.PointerReleasedEvent, _releasedHandler!, RoutingStrategies.Tunnel);
            
            AssociatedObject.RemoveHandler(InputElement.PointerMovedEvent, _movedHandler!);
            AssociatedObject.AddHandler(InputElement.PointerMovedEvent, _movedHandler!, RoutingStrategies.Tunnel);
            
            AssociatedObject.RemoveHandler(InputElement.PointerCaptureLostEvent, _captureLostHandler!);
            AssociatedObject.AddHandler(InputElement.PointerCaptureLostEvent, _captureLostHandler!, RoutingStrategies.Tunnel);
        }
    }

    private void UnregisterHandlers()
    {
        if (AssociatedObject is not null && _pressedHandler is not null)
        {
            AssociatedObject.RemoveHandler(InputElement.PointerPressedEvent, _pressedHandler);
            AssociatedObject.RemoveHandler(InputElement.PointerReleasedEvent, _releasedHandler!);
            AssociatedObject.RemoveHandler(InputElement.PointerMovedEvent, _movedHandler!);
            AssociatedObject.RemoveHandler(InputElement.PointerCaptureLostEvent, _captureLostHandler!);
        }
    }

    private void PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (AssociatedObject == null) 
        {
            System.Diagnostics.Debug.WriteLine($"[ItemDragBehavior] PointerPressed REJECTED - No AssociatedObject (Behavior: {GetHashCode()})");
            return;
        }

        System.Diagnostics.Debug.WriteLine($"[ItemDragBehavior] PointerPressed (Behavior: {GetHashCode()}, Object: {AssociatedObject.GetHashCode()}): Captured={_captured}, EnableDrag={_enableDrag}");

        var properties = e.GetCurrentPoint(AssociatedObject).Properties;
        if (properties.IsLeftButtonPressed && IsEnabled)
        {
            var itemsControl = FindItemsControl(AssociatedObject);
            if (itemsControl is not null)
            {
                _enableDrag = true;
                _dragStarted = false;
                _start = e.GetPosition(itemsControl);
                _draggedIndex = -1;
                _targetIndex = -1;
                _itemsControl = itemsControl;
                _draggedContainer = AssociatedObject;

                System.Diagnostics.Debug.WriteLine($"[ItemDragBehavior] PointerPressed - Setup: DraggedIndex={_itemsControl.IndexFromContainer(_draggedContainer)}");

                if (_draggedContainer is not null)
                {
                    SetDraggingPseudoClasses(_draggedContainer, true);
                }

                AddTransforms(_itemsControl);

                _pointer = e.Pointer;
                _captured = true;
            }
            else
            {
                System.Diagnostics.Debug.WriteLine($"[ItemDragBehavior] PointerPressed - FAILED: ItemsControl not found. Parent={AssociatedObject.Parent?.GetType().Name}, VisualParent={AssociatedObject.GetVisualParent()?.GetType().Name}");
            }
        }
    }

    private ItemsControl? FindItemsControl(Control? control)
    {
        if (control == null) return null;
        
        // Try visual tree
        var itemsControl = control.FindAncestorOfType<ItemsControl>();
        if (itemsControl != null) return itemsControl;

        // Try manual visual parent traversal
        Visual? v = control;
        while (v != null)
        {
            if (v is ItemsControl ic) return ic;
            v = v.GetVisualParent();
        }

        // Try logical tree
        StyledElement? l = control;
        while (l != null)
        {
            if (l is ItemsControl ic) return ic;
            l = l.Parent;
        }

        return null;
    }

    private void PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (AssociatedObject == null) return;
        System.Diagnostics.Debug.WriteLine($"[ItemDragBehavior] PointerReleased (Behavior: {GetHashCode()}, Object: {AssociatedObject.GetHashCode()}): Captured={_captured}, DragStarted={_dragStarted}");
        if (_captured)
        {
            if (e.InitialPressMouseButton == MouseButton.Left)
            {
                Released();
            }

            _captured = false;
        }
    }

    private void PointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (AssociatedObject == null) return;
        System.Diagnostics.Debug.WriteLine($"[ItemDragBehavior] PointerCaptureLost (Behavior: {GetHashCode()}, Object: {AssociatedObject.GetHashCode()})");
        Released();
        _captured = false;
    }

    private void Released()
    {
        if (!_enableDrag)
        {
            return;
        }

        System.Diagnostics.Debug.WriteLine($"[ItemDragBehavior] Released - Executing (Behavior: {GetHashCode()})");

        _enableDrag = false;

        RemoveTransforms(_itemsControl);

        if (_itemsControl is not null)
        {
            foreach (var control in _itemsControl.GetRealizedContainers())
            {
                SetDraggingPseudoClasses(control, true);
            }
        }

        // CRITICAL: Release capture BEFORE performing the move.
        // If we move while captured, the item detaches and the capture system gets confused.
        if (_pointer != null)
        {
            System.Diagnostics.Debug.WriteLine($"[ItemDragBehavior] Releasing Pointer Capture BEFORE move (Behavior: {GetHashCode()})");
            _pointer.Capture(null);
            _pointer = null;
        }

        if (_dragStarted)
        {
            if (_draggedIndex >= 0 && _targetIndex >= 0 && _draggedIndex != _targetIndex)
            {
                System.Diagnostics.Debug.WriteLine($"[ItemDragBehavior] Executing Move: {_draggedIndex} -> {_targetIndex} (Behavior: {GetHashCode()})");
                MoveDraggedItem(_itemsControl, _draggedIndex, _targetIndex);
            }
        }

        if (_itemsControl is not null)
        {
            foreach (var control in _itemsControl.GetRealizedContainers())
            {
                SetDraggingPseudoClasses(control, false);
            }
        }

        if (_draggedContainer is not null)
        {
            SetDraggingPseudoClasses(_draggedContainer, false);
        }

        _draggedIndex = -1;
        _targetIndex = -1;
        _dragStarted = false;
        _itemsControl = null;
        _draggedContainer = null;

        System.Diagnostics.Debug.WriteLine($"[ItemDragBehavior] Released - Finished (Behavior: {GetHashCode()})");
    }

    private void AddTransforms(ItemsControl? itemsControl)
    {
        if (itemsControl?.Items is null)
        {
            return;
        }

        var i = 0;

        foreach (var _ in itemsControl.Items)
        {
            var container = itemsControl.ContainerFromIndex(i);
            if (container is not null)
            {
                SetTranslateTransform(container, 0, 0);
            }
  
            i++;
        }  
    }

    private void RemoveTransforms(ItemsControl? itemsControl)
    {
        if (itemsControl?.Items is null)
        {
            return;
        }

        var i = 0;

        foreach (var _ in itemsControl.Items)
        {
            var container = itemsControl.ContainerFromIndex(i);
            if (container is not null)
            {
                SetTranslateTransform(container, 0, 0);
            }
  
            i++;
        }  
    }

    private void MoveDraggedItem(ItemsControl? itemsControl, int draggedIndex, int targetIndex)
    {
        if (itemsControl?.ItemsSource is IList itemsSource)
        {
            bool moved = false;
            try 
            {
                // Try to use Move method if it exists (ObservableCollection)
#pragma warning disable IL2075
                var moveMethod = itemsSource.GetType().GetMethod("Move", new[] { typeof(int), typeof(int) });
#pragma warning restore IL2075
                if (moveMethod != null)
                {
                    System.Diagnostics.Debug.WriteLine($"[ItemDragBehavior] Calling ObservableCollection.Move({draggedIndex}, {targetIndex})");
                    moveMethod.Invoke(itemsSource, new object[] { draggedIndex, targetIndex });
                    moved = true;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ItemDragBehavior] MoveDraggedItem - Move failed: {ex.Message}");
            }

            if (!moved)
            {
                System.Diagnostics.Debug.WriteLine($"[ItemDragBehavior] Calling RemoveAt/Insert({draggedIndex}, {targetIndex})");
                var draggedItem = itemsSource[draggedIndex];
                itemsSource.RemoveAt(draggedIndex);
                itemsSource.Insert(targetIndex, draggedItem);
            }

            if (itemsControl is SelectingItemsControl selectingItemsControl)
            {
                selectingItemsControl.SelectedIndex = targetIndex;
            }

            // CRITICAL: Manually ensure the new container at the target index has the behavior.
            // Avalonia's style system often fails to re-apply behaviors during a Move operation.
            Dispatcher.UIThread.Post(() =>
            {
                var newContainer = itemsControl.ContainerFromIndex(targetIndex);
                if (newContainer != null)
                {
                    var behaviors = Interaction.GetBehaviors(newContainer);
                    if (behaviors.Count == 0 || !behaviors.OfType<ItemDragBehavior>().Any())
                    {
                        System.Diagnostics.Debug.WriteLine($"[ItemDragBehavior] RECOVERY: Manually re-attaching behavior to container at index {targetIndex}");
                        behaviors.Add(new ItemDragBehavior 
                        { 
                            Orientation = this.Orientation,
                            HorizontalDragThreshold = this.HorizontalDragThreshold,
                            VerticalDragThreshold = this.VerticalDragThreshold
                        });
                    }
                }
            }, DispatcherPriority.Render);
        }
        else
        {
            if (itemsControl?.Items is {IsReadOnly: false} itemCollection)
            {
                var draggedItem = itemCollection[draggedIndex];
                itemCollection.RemoveAt(draggedIndex);
                itemCollection.Insert(targetIndex, draggedItem);

                var control = itemsControl?.ContainerFromIndex(targetIndex);
                if (control is not null)
                {
                    Attach(control);
                }
                if (itemsControl is SelectingItemsControl selectingItemsControl)
                {
                    selectingItemsControl.SelectedIndex = targetIndex;
                } 
            }
        }
    }

    private void PointerMoved(object? sender, PointerEventArgs e)
    {
        if (AssociatedObject == null) return;
        var properties = e.GetCurrentPoint(AssociatedObject).Properties;
        if (_captured
            && properties.IsLeftButtonPressed && IsEnabled)
        {
            if (_itemsControl?.Items is null || _draggedContainer?.RenderTransform is null || !_enableDrag)
            {
                return;
            }

            var orientation = Orientation;
            var position = e.GetPosition(_itemsControl);
            var delta = orientation == Orientation.Horizontal ? position.X - _start.X : position.Y - _start.Y;

            if (!_dragStarted)
            {
                var diff = _start - position;
                var horizontalDragThreshold = HorizontalDragThreshold;
                var verticalDragThreshold = VerticalDragThreshold;

                if (orientation == Orientation.Horizontal)
                {
                    if (Math.Abs(diff.X) > horizontalDragThreshold)
                    {
                        _dragStarted = true;
                    }
                    else
                    {
                        return;
                    }
                }
                else
                {
                    if (Math.Abs(diff.Y) > verticalDragThreshold)
                    {
                        _dragStarted = true;
                    }
                    else
                    {
                        return;
                    }
                }

                if (_dragStarted)
                {
                    System.Diagnostics.Debug.WriteLine($"[ItemDragBehavior] Drag Started (Behavior: {GetHashCode()})");
                    _pointer?.Capture(AssociatedObject);
                }
            }

            if (orientation == Orientation.Horizontal)
            {
                SetTranslateTransform(_draggedContainer, delta, 0);
            }
            else
            {
                SetTranslateTransform(_draggedContainer, 0, delta);
            }

            _draggedIndex = _itemsControl.IndexFromContainer(_draggedContainer);
            _targetIndex = -1;

            var draggedBounds = _draggedContainer.Bounds;

            var draggedStart = orientation == Orientation.Horizontal ? draggedBounds.X : draggedBounds.Y;

            var draggedDeltaStart = orientation == Orientation.Horizontal
                ? draggedBounds.X + delta
                : draggedBounds.Y + delta;

            var draggedDeltaEnd = orientation == Orientation.Horizontal
                ? draggedBounds.X + delta + draggedBounds.Width
                : draggedBounds.Y + delta + draggedBounds.Height;

            var i = 0;

            foreach (var _ in _itemsControl.Items)
            {
                var targetContainer = _itemsControl.ContainerFromIndex(i);
                if (targetContainer?.RenderTransform is null || ReferenceEquals(targetContainer, _draggedContainer))
                {
                    i++;
                    continue;
                }

                var targetBounds = targetContainer.Bounds;

                var targetStart = orientation == Orientation.Horizontal ? targetBounds.X : targetBounds.Y;

                var targetMid = orientation == Orientation.Horizontal
                    ? targetBounds.X + targetBounds.Width / 2
                    : targetBounds.Y + targetBounds.Height / 2;

                var targetIndex = _itemsControl.IndexFromContainer(targetContainer);

                if (targetStart > draggedStart && draggedDeltaEnd >= targetMid)
                {
                    if (orientation == Orientation.Horizontal)
                    {
                        SetTranslateTransform(targetContainer, -draggedBounds.Width, 0);
                    }
                    else
                    {
                        SetTranslateTransform(targetContainer, 0, -draggedBounds.Height);
                    }

                    _targetIndex = _targetIndex == -1 ? targetIndex :
                        targetIndex > _targetIndex ? targetIndex : _targetIndex;
                }
                else if (targetStart < draggedStart && draggedDeltaStart <= targetMid)
                {
                    if (orientation == Orientation.Horizontal)
                    {
                        SetTranslateTransform(targetContainer, draggedBounds.Width, 0);
                    }
                    else
                    {
                        SetTranslateTransform(targetContainer, 0, draggedBounds.Height);
                    }

                    _targetIndex = _targetIndex == -1 ? targetIndex :
                        targetIndex < _targetIndex ? targetIndex : _targetIndex;
                }
                else
                {
                    if (orientation == Orientation.Horizontal)
                    {
                        SetTranslateTransform(targetContainer, 0, 0);
                    }
                    else
                    {
                        SetTranslateTransform(targetContainer, 0, 0);
                    }
                }

                i++;
            }
        }
    }

    private void SetDraggingPseudoClasses(Control control, bool isDragging)
    {
        if (isDragging)
        {
            ((IPseudoClasses)control.Classes).Add(":dragging");
        }
        else
        {
            ((IPseudoClasses)control.Classes).Remove(":dragging");
        }
    }

    private void SetTranslateTransform(Control control, double x, double y)
    {
        var transformBuilder = new TransformOperations.Builder(1);
        transformBuilder.AppendTranslate(x, y);
        control.RenderTransform = transformBuilder.Build();
    }
}
