using RW.Common.WPF.Helpers;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Shortcuts;

namespace YiffBrowser.BaseFramework.Extensions;

public static class ListBoxItemClickExtension {

	public const double ClickDragThreshold = 12.0;

	public static readonly RoutedEvent DragThresholdExceededEvent = EventManager.RegisterRoutedEvent(
		"DragThresholdExceeded",
		RoutingStrategy.Bubble,
		typeof(MouseEventHandler),
		typeof(ListBoxItemClickExtension)
	);

	public static void AddDragThresholdExceededHandler(DependencyObject d, MouseEventHandler handler) {
		if (d is UIElement element) {
			element.AddHandler(DragThresholdExceededEvent, handler);
		}
	}

	public static void RemoveDragThresholdExceededHandler(DependencyObject d, MouseEventHandler handler) {
		if (d is UIElement element) {
			element.RemoveHandler(DragThresholdExceededEvent, handler);
		}
	}

	private static readonly DependencyProperty PressOriginProperty = DependencyProperty.RegisterAttached(
		"PressOrigin",
		typeof(Point?),
		typeof(ListBoxItemClickExtension),
		new PropertyMetadata(null)
	);

	public static bool GetAllowSelection(DependencyObject obj) => (bool)obj.GetValue(AllowSelectionProperty);

	public static void SetAllowSelection(DependencyObject obj, bool value) => obj.SetValue(AllowSelectionProperty, value);

	public static readonly DependencyProperty AllowSelectionProperty = DependencyProperty.RegisterAttached(
		"AllowSelection",
		typeof(bool),
		typeof(ListBoxItemClickExtension),
		new PropertyMetadata(false)
	);

	public static bool GetIsPressed(DependencyObject obj) => (bool)obj.GetValue(IsPressedProperty);

	public static void SetIsPressed(DependencyObject obj, bool value) => obj.SetValue(IsPressedProperty, value);

	public static readonly DependencyProperty IsPressedProperty = DependencyProperty.RegisterAttached(
		"IsPressed",
		typeof(bool),
		typeof(ListBoxItemClickExtension),
		new PropertyMetadata(false)
	);

	public static object GetClickCommandParameter(DependencyObject obj) => obj.GetValue(ClickCommandParameterProperty);

	public static void SetClickCommandParameter(DependencyObject obj, object value) => obj.SetValue(ClickCommandParameterProperty, value);

	public static readonly DependencyProperty ClickCommandParameterProperty = DependencyProperty.RegisterAttached(
		"ClickCommandParameter",
		typeof(object),
		typeof(ListBoxItemClickExtension),
		new PropertyMetadata(null)
	);

	public static ICommand GetClickCommand(DependencyObject obj) => (ICommand)obj.GetValue(ClickCommandProperty);

	public static void SetClickCommand(DependencyObject obj, ICommand value) => obj.SetValue(ClickCommandProperty, value);

	public static readonly DependencyProperty ClickCommandProperty = DependencyProperty.RegisterAttached(
		"ClickCommand",
		typeof(ICommand),
		typeof(ListBoxItemClickExtension),
		new PropertyMetadata(null, OnClickCommandChanged)
	);

	private static void OnClickCommandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is ListBoxItem listBoxItem) {
			listBoxItem.PreviewMouseLeftButtonDown -= ListBoxItem_MouseLeftButtonDown;
			listBoxItem.PreviewMouseLeftButtonUp -= ListBoxItem_MouseLeftButtonUp;
			listBoxItem.PreviewMouseMove -= ListBoxItem_MouseMove;
			listBoxItem.LostMouseCapture -= ListBoxItem_LostMouseCapture;
			listBoxItem.ContextMenuOpening -= ListBoxItem_ContextMenuOpening;
			if (e.NewValue is ICommand) {
				listBoxItem.PreviewMouseLeftButtonDown += ListBoxItem_MouseLeftButtonDown;
				listBoxItem.PreviewMouseLeftButtonUp += ListBoxItem_MouseLeftButtonUp;
				listBoxItem.PreviewMouseMove += ListBoxItem_MouseMove;
				listBoxItem.LostMouseCapture += ListBoxItem_LostMouseCapture;
				listBoxItem.ContextMenuOpening += ListBoxItem_ContextMenuOpening;
			}
		}
	}

	private static bool IsUnderInteractive(object? source) {
		for (DependencyObject? current = source as DependencyObject; current != null; current = ViewHelper.GetParent(current)) {
			if (current is ListBoxItem) {
				return false;
			}

			if (current is ButtonBase or TextBoxBase or PasswordBox) {
				return true;
			}
		}

		return false;
	}

	private static Point GetReferencePosition(ListBoxItem listBoxItem, MouseEventArgs e) {
		IInputElement? reference = Window.GetWindow(listBoxItem) ?? PresentationSource.FromVisual(listBoxItem)?.RootVisual as IInputElement;
		return reference != null ? e.GetPosition(reference) : e.GetPosition(listBoxItem);
	}

	private static void ExecuteClick(ListBoxItem listBoxItem) {
		ICommand command = GetClickCommand(listBoxItem);
		if (command != null) {
			object parameter = GetClickCommandParameter(listBoxItem);
			if (command.CanExecute(parameter)) {
				command.Execute(parameter);
			}
		}

		if (GetAllowSelection(listBoxItem)) {
			listBoxItem.IsSelected = !listBoxItem.IsSelected;
		}
	}

	private static bool HasExceededDragThreshold(ListBoxItem listBoxItem, Point currentPosition) {
		if (listBoxItem.GetValue(PressOriginProperty) is Point origin) {
			return (currentPosition - origin).Length > ClickDragThreshold;
		}
		return false;
	}

	private static void CancelPress(ListBoxItem listBoxItem) {
		listBoxItem.ClearValue(PressOriginProperty);
		SetIsPressed(listBoxItem, false);
		if (listBoxItem.IsMouseCaptured) {
			listBoxItem.ReleaseMouseCapture();
		}
	}

	private static void ListBoxItem_ContextMenuOpening(object sender, ContextMenuEventArgs e) {
		if (sender is ListBoxItem listBoxItem) {
			CancelPress(listBoxItem);
		}
	}

	private static void ListBoxItem_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
		if (IsUnderInteractive(e.OriginalSource)) {
			return;
		}

		if (sender is ListBoxItem listBoxItem) {
			e.Handled = true;
			if (listBoxItem.Focusable) {
				listBoxItem.Focus();
			}
			if (e.ButtonState == MouseButtonState.Pressed) {
				listBoxItem.SetValue(PressOriginProperty, GetReferencePosition(listBoxItem, e));
				SetIsPressed(listBoxItem, true);

				// Do NOT call CaptureMouse() for touch/stylus-promoted events so parent ScrollViewer can pan freely.
				if (e.StylusDevice == null) {
					listBoxItem.CaptureMouse();
					if (!listBoxItem.IsMouseCaptured) {
						listBoxItem.ClearValue(PressOriginProperty);
						SetIsPressed(listBoxItem, false);
					}
				}
			}
		}
	}

	private static void ListBoxItem_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) {
		if (IsUnderInteractive(e.OriginalSource)) {
			return;
		}

		if (sender is ListBoxItem listBoxItem) {
			e.Handled = true;
			bool exceeded = HasExceededDragThreshold(listBoxItem, GetReferencePosition(listBoxItem, e));
			bool wasPressed = GetIsPressed(listBoxItem) && !exceeded;
			CancelPress(listBoxItem);
			if (wasPressed) {
				ExecuteClick(listBoxItem);
			}
		}
	}

	private static void ListBoxItem_LostMouseCapture(object sender, MouseEventArgs e) {
		if (sender is ListBoxItem listBoxItem) {
			if (e.OriginalSource == listBoxItem) {
				if (listBoxItem.IsKeyboardFocused && !IsInMainFocusScope(listBoxItem)) {
					Keyboard.Focus(null);
					Window? hostWindow = Window.GetWindow(listBoxItem);
					_ = listBoxItem.Dispatcher.BeginInvoke(() => {
						if (!ShortcutInputGuard.IsLiveInputElement(Keyboard.FocusedElement as DependencyObject)) {
							WindowBase.RestoreWindowKeyboardFocus(hostWindow ?? Window.GetWindow(listBoxItem));
						}
					}, DispatcherPriority.Input);
				}
				listBoxItem.ClearValue(PressOriginProperty);
				SetIsPressed(listBoxItem, false);
			}
		}
	}

	private static bool IsInMainFocusScope(DependencyObject dependencyObject) {
		if (FocusManager.GetFocusScope(dependencyObject) is Visual reference) {
			return ViewHelper.GetParent(reference) == null;
		}
		return true;
	}

	private static void ListBoxItem_MouseMove(object sender, MouseEventArgs e) {
		if (IsUnderInteractive(e.OriginalSource)) {
			return;
		}

		if (sender is ListBoxItem listBoxItem) {
			if (e.StylusDevice != null) {
				if (GetIsPressed(listBoxItem) && HasExceededDragThreshold(listBoxItem, GetReferencePosition(listBoxItem, e))) {
					CancelPress(listBoxItem);
				}
				return;
			}

			if (listBoxItem.IsMouseCaptured && Mouse.PrimaryDevice.LeftButton == MouseButtonState.Pressed) {
				if (HasExceededDragThreshold(listBoxItem, GetReferencePosition(listBoxItem, e))) {
					CancelPress(listBoxItem);
					MouseEventArgs dragArgs = new(e.MouseDevice, e.Timestamp, e.StylusDevice) {
						RoutedEvent = DragThresholdExceededEvent,
						Source = listBoxItem,
					};
					listBoxItem.RaiseEvent(dragArgs);
					return;
				}

				Point position = Mouse.PrimaryDevice.GetPosition(listBoxItem);
				bool isPressed = GetIsPressed(listBoxItem);
				if (position.X >= 0.0 && position.X <= listBoxItem.ActualWidth && position.Y >= 0.0 && position.Y <= listBoxItem.ActualHeight) {
					if (!isPressed) {
						SetIsPressed(listBoxItem, true);
					}
				} else if (isPressed) {
					SetIsPressed(listBoxItem, false);
				}
				e.Handled = true;
			}
		}
	}

	internal static bool TestIsUnderInteractive(object? source) => IsUnderInteractive(source);

}
