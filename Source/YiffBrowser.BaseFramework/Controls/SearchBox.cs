using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace YiffBrowser.BaseFramework.Controls;

/// <summary>
/// Native TextBox-derived search input with clear button, Enter-to-search, search trigger button,
/// SearchStarted event, and Command execution.
/// </summary>
[TemplatePart(Name = ElementSearchButton, Type = typeof(Button))]
public class SearchBox : TextBox {
	private const string ElementSearchButton = "PART_SearchButton";

	private Button? searchButton;

	static SearchBox() {
		DefaultStyleKeyProperty.OverrideMetadata(
			typeof(SearchBox),
			new FrameworkPropertyMetadata(typeof(SearchBox)));
	}

	public static readonly RoutedEvent SearchStartedEvent = EventManager.RegisterRoutedEvent(
		nameof(SearchStarted),
		RoutingStrategy.Bubble,
		typeof(EventHandler<ValueEventArgs<string>>),
		typeof(SearchBox));

	public event EventHandler<ValueEventArgs<string>> SearchStarted {
		add => AddHandler(SearchStartedEvent, value);
		remove => RemoveHandler(SearchStartedEvent, value);
	}

	public static readonly DependencyProperty CommandProperty = DependencyProperty.Register(
		nameof(Command),
		typeof(ICommand),
		typeof(SearchBox),
		new PropertyMetadata(null));

	public ICommand? Command {
		get => (ICommand?)GetValue(CommandProperty);
		set => SetValue(CommandProperty, value);
	}

	public static readonly DependencyProperty CommandParameterProperty = DependencyProperty.Register(
		nameof(CommandParameter),
		typeof(object),
		typeof(SearchBox),
		new PropertyMetadata(null));

	public object? CommandParameter {
		get => GetValue(CommandParameterProperty);
		set => SetValue(CommandParameterProperty, value);
	}

	public override void OnApplyTemplate() {
		base.OnApplyTemplate();

		if (searchButton is not null) {
			searchButton.Click -= SearchButton_Click;
		}

		searchButton = GetTemplateChild(ElementSearchButton) as Button;

		if (searchButton is not null) {
			searchButton.Click += SearchButton_Click;
		}
	}

	protected override void OnKeyDown(KeyEventArgs e) {
		base.OnKeyDown(e);
		if (e.Key == Key.Enter && !e.Handled) {
			TriggerSearch();
			e.Handled = true;
		}
	}

	private void SearchButton_Click(object sender, RoutedEventArgs e) => TriggerSearch();

	public void TriggerSearch() {
		string query = Text ?? string.Empty;
		RaiseEvent(new ValueEventArgs<string>(SearchStartedEvent, this, query));

		ICommand? command = Command;
		object? param = CommandParameter ?? query;
		if (command is not null && command.CanExecute(param)) {
			command.Execute(param);
		}
	}
}
