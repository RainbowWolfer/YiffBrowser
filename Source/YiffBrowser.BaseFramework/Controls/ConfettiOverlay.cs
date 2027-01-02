using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace YiffBrowser.BaseFramework.Controls;

/// <summary>
/// Options for launching a festive confetti burst on a <see cref="ConfettiOverlay"/>.
/// </summary>
public sealed class ConfettiOptions {
	public string Token { get; set; } = string.Empty;
	public int ParticleCount { get; set; } = 50;
	public double Angle { get; set; } = 90.0;
	public double Spread { get; set; } = 60.0;
	public double StartVelocity { get; set; } = 45.0;
	public double Gravity { get; set; } = 0.9;
	public double Drift { get; set; }
	public int Ticks { get; set; } = 160;
	public Point Origin { get; set; } = new(0.5, 0.5);
	public IReadOnlyList<string>? Colors { get; set; }
	public IReadOnlyList<string>? Shapes { get; set; }
	public double Scalar { get; set; } = 1.0;
}

/// <summary>
/// Lightweight overlay container that animates confetti particles on a hit-test-invisible Canvas
/// using CompositionTarget.Rendering ONLY while particles are active (zero idle cost).
/// </summary>
[TemplatePart(Name = ElementCanvas, Type = typeof(Canvas))]
public class ConfettiOverlay : ContentControl {
	private const string ElementCanvas = "PART_ConfettiCanvas";
	private static readonly Dictionary<string, WeakReference<ConfettiOverlay>> Registry = new(StringComparer.Ordinal);

	private Canvas? particleCanvas;
	private readonly List<Particle> activeParticles = [];
	private bool isRenderingHooked;

	static ConfettiOverlay() {
		DefaultStyleKeyProperty.OverrideMetadata(
			typeof(ConfettiOverlay),
			new FrameworkPropertyMetadata(typeof(ConfettiOverlay)));
	}

	public ConfettiOverlay() {
		Unloaded += (_, _) => StopAndClear();
	}

	public static readonly DependencyProperty TokenProperty = DependencyProperty.Register(
		nameof(Token),
		typeof(string),
		typeof(ConfettiOverlay),
		new PropertyMetadata(string.Empty, OnTokenChanged));

	public string Token {
		get => (string)GetValue(TokenProperty);
		set => SetValue(TokenProperty, value);
	}

	private static void OnTokenChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is not ConfettiOverlay overlay) {
			return;
		}

		if (e.OldValue is string oldToken && !string.IsNullOrEmpty(oldToken)
			&& Registry.TryGetValue(oldToken, out WeakReference<ConfettiOverlay>? existing)
			&& existing.TryGetTarget(out ConfettiOverlay? target)
			&& ReferenceEquals(target, overlay)) {
			Registry.Remove(oldToken);
		}

		if (e.NewValue is string newToken && !string.IsNullOrEmpty(newToken)) {
			Registry[newToken] = new WeakReference<ConfettiOverlay>(overlay);
		}
	}

	public static void Fire(ConfettiOptions options) {
		if (options is null || string.IsNullOrEmpty(options.Token)) {
			return;
		}

		if (Registry.TryGetValue(options.Token, out WeakReference<ConfettiOverlay>? reference)
			&& reference.TryGetTarget(out ConfettiOverlay? overlay)) {
			if (overlay.CheckAccess()) {
				overlay.SpawnBurst(options);
			} else {
				_ = overlay.Dispatcher.BeginInvoke(() => overlay.SpawnBurst(options));
			}
		}
	}

	public override void OnApplyTemplate() {
		base.OnApplyTemplate();
		particleCanvas = GetTemplateChild(ElementCanvas) as Canvas;
	}

	private void SpawnBurst(ConfettiOptions options) {
		if (particleCanvas is null || !IsVisible || ActualWidth <= 0 || ActualHeight <= 0) {
			return;
		}

		Brush[] brushes = BuildBrushes(options.Colors);
		bool circleOnly = options.Shapes is { Count: > 0 } shapes
			&& shapes.All(s => string.Equals(s, "circle", StringComparison.OrdinalIgnoreCase));

		double originX = options.Origin.X * ActualWidth;
		double originY = options.Origin.Y * ActualHeight;
		double baseAngleRad = options.Angle * Math.PI / 180.0;
		double spreadRad = options.Spread * Math.PI / 180.0;
		int count = Math.Clamp(options.ParticleCount, 1, 150);
		int ticks = Math.Clamp(options.Ticks, 40, 400);

		for (int i = 0; i < count; i++) {
			double angle = baseAngleRad + (Random.Shared.NextDouble() - 0.5) * spreadRad;
			double speed = (options.StartVelocity * 0.28) * (0.55 + Random.Shared.NextDouble() * 0.75);
			double size = (6.0 + Random.Shared.NextDouble() * 4.0) * options.Scalar;
			Brush brush = brushes[i % brushes.Length];

			Shape shape = circleOnly
				? new Ellipse { Width = size, Height = size, Fill = brush }
				: new Rectangle { Width = size, Height = size * 0.6, Fill = brush, RadiusX = 1, RadiusY = 1 };

			RotateTransform rotate = new(Random.Shared.NextDouble() * 360.0);
			shape.RenderTransformOrigin = new Point(0.5, 0.5);
			shape.RenderTransform = rotate;

			Canvas.SetLeft(shape, originX);
			Canvas.SetTop(shape, originY);
			particleCanvas.Children.Add(shape);

			activeParticles.Add(new Particle(
				shape,
				rotate,
				originX,
				originY,
				Math.Cos(angle) * speed,
				-Math.Sin(angle) * speed,
				options.Gravity * 0.16,
				options.Drift * 0.12 + (Random.Shared.NextDouble() - 0.5) * 0.08,
				(Random.Shared.NextDouble() - 0.5) * 14.0,
				ticks));
		}

		if (!isRenderingHooked && activeParticles.Count > 0) {
			isRenderingHooked = true;
			CompositionTarget.Rendering += OnCompositionRendering;
		}
	}

	private void OnCompositionRendering(object? sender, EventArgs e) {
		if (particleCanvas is null || activeParticles.Count == 0) {
			StopAndClear();
			return;
		}

		for (int i = activeParticles.Count - 1; i >= 0; i--) {
			Particle p = activeParticles[i];
			p.Tick++;
			p.Vx = p.Vx * 0.96 + p.Drift;
			p.Vy = p.Vy * 0.96 + p.Gravity;
			p.X += p.Vx;
			p.Y += p.Vy;
			p.Angle += p.AngularVelocity;

			if (p.Tick >= p.TotalTicks || p.Y > ActualHeight + 40) {
				particleCanvas.Children.Remove(p.Visual);
				activeParticles.RemoveAt(i);
				continue;
			}

			Canvas.SetLeft(p.Visual, p.X);
			Canvas.SetTop(p.Visual, p.Y);
			p.Rotate.Angle = p.Angle;

			double lifeRatio = (double)p.Tick / p.TotalTicks;
			if (lifeRatio > 0.7) {
				p.Visual.Opacity = Math.Clamp((1.0 - lifeRatio) / 0.3, 0.0, 1.0);
			}
		}

		if (activeParticles.Count == 0) {
			StopAndClear();
		}
	}

	private void StopAndClear() {
		if (isRenderingHooked) {
			isRenderingHooked = false;
			CompositionTarget.Rendering -= OnCompositionRendering;
		}
		activeParticles.Clear();
		particleCanvas?.Children.Clear();
	}

	private static Brush[] BuildBrushes(IReadOnlyList<string>? hexColors) {
		IReadOnlyList<string> source = hexColors is { Count: > 0 }
			? hexColors
			: ["#26CCFF", "#A25AFD", "#FF5E7E", "#88FF5A", "#FCFF42"];

		List<Brush> list = [];
		foreach (string hex in source) {
			try {
				if (ColorConverter.ConvertFromString(hex) is Color color) {
					SolidColorBrush brush = new(color);
					brush.Freeze();
					list.Add(brush);
				}
			} catch {
			}
		}
		if (list.Count == 0) {
			list.Add(Brushes.DodgerBlue);
		}
		return [.. list];
	}

	private sealed class Particle(
		Shape visual,
		RotateTransform rotate,
		double x,
		double y,
		double vx,
		double vy,
		double gravity,
		double drift,
		double angularVelocity,
		int totalTicks) {
		public Shape Visual { get; } = visual;
		public RotateTransform Rotate { get; } = rotate;
		public double X { get; set; } = x;
		public double Y { get; set; } = y;
		public double Vx { get; set; } = vx;
		public double Vy { get; set; } = vy;
		public double Gravity { get; } = gravity;
		public double Drift { get; } = drift;
		public double AngularVelocity { get; } = angularVelocity;
		public double Angle { get; set; } = rotate.Angle;
		public int Tick { get; set; }
		public int TotalTicks { get; } = totalTicks;
	}
}
