using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using JobSender.App.ViewModels;

namespace JobSender.App.Views;

public partial class RolesView
{
    private readonly DispatcherTimer _scroll = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private RoleItemViewModel? _dragged;
    private IPointer? _pointer;
    private Point _start, _position;
    private int _slot;
    private ScrollViewer? _viewer;

    private void EnableSorting()
    {
        RoleList.AddHandler(PointerPressedEvent, BeginSort, RoutingStrategies.Tunnel);
        RoleList.PointerMoved += MoveSort;
        RoleList.AddHandler(PointerReleasedEvent, EndSort, RoutingStrategies.Tunnel);
        RoleList.PointerCaptureLost += (_, _) => ResetSort();
        DetachedFromVisualTree += (_, _) => ResetSort();
        _scroll.Tick += (_, _) =>
        {
            if (_viewer == null) return;
            double y = _position.Y, height = RoleList.Bounds.Height;
            double speed = y < 36 ? y - 36 : Math.Max(0, y - height + 36);
            if (speed == 0) return;
            _viewer.Offset = new Vector(0, _viewer.Offset.Y + Math.Clamp(speed / 3, -14, 14));
            UpdateDrop();
        };
    }

    private void BeginSort(object? sender, PointerPressedEventArgs e)
    {
        if (_pointer != null || !e.GetCurrentPoint(RoleList).Properties.IsLeftButtonPressed ||
            e.Source is not Visual source || DataContext is not RolesViewModel vm ||
            vm.IsEditing || vm.IsConfirmingDelete) return;
        var grip = source.GetSelfAndVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Classes.Contains("dragGrip"));
        if (grip?.DataContext is not RoleItemViewModel item) return;
        e.Handled = true;
        e.Pointer.Capture(RoleList);
        _pointer = e.Pointer;
        _dragged = item;
        _start = e.GetPosition(RoleList);
        _viewer = RoleList.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
        DragTitle.Text = item.Title;
    }

    private void MoveSort(object? sender, PointerEventArgs e)
    {
        if (e.Pointer != _pointer) return;
        e.Handled = true;
        _position = e.GetPosition(RoleList);
        if (!DragLayer.IsVisible && Math.Abs(_position.Y - _start.Y) < 4) return;
        DragLayer.IsVisible = true;
        UpdateDrop();
        if (!_scroll.IsEnabled) _scroll.Start();
    }

    private void UpdateDrop()
    {
        _slot = -1;
        if (DataContext is not RolesViewModel vm) return;
        double line = 0;
        foreach (var row in RoleList.GetVisualDescendants().OfType<ListBoxItem>()
                     .Where(r => r.IsVisible).OrderBy(r => RoleList.IndexFromContainer(r)))
        {
            if (row.DataContext is not RoleItemViewModel role ||
                row.TranslatePoint(default, RoleList) is not Point top) continue;
            int index = vm.Roles.IndexOf(role);
            if (index < 0) continue;
            if (_position.Y < top.Y + row.Bounds.Height / 2)
            {
                _slot = index;
                line = top.Y;
                break;
            }
            _slot = index + 1;
            line = top.Y + row.Bounds.Height;
        }
        DropLine.Width = RoleList.Bounds.Width;
        Canvas.SetTop(DropLine, Math.Clamp(line - 1, 0, Math.Max(0, RoleList.Bounds.Height - 3)));
        Canvas.SetTop(DragCard, Math.Clamp(_position.Y - 16, 0, Math.Max(0, RoleList.Bounds.Height - 36)));
    }

    private void EndSort(object? sender, PointerReleasedEventArgs e)
    {
        if (e.Pointer != _pointer) return;
        e.Handled = true;
        var item = _dragged;
        var point = e.GetPosition(RoleList);
        bool drop = DragLayer.IsVisible && new Rect(RoleList.Bounds.Size).Contains(point);
        if (drop) { _position = point; UpdateDrop(); }
        int slot = _slot;
        ResetSort();
        if (drop && item != null && DataContext is RolesViewModel vm) vm.MoveRole(item, slot);
    }

    private void ResetSort()
    {
        _scroll.Stop();
        DragLayer.IsVisible = false;
        _dragged = null;
        _viewer = null;
        var pointer = _pointer;
        _pointer = null;
        if (pointer?.Captured == RoleList) pointer.Capture(null);
    }
}
