using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace ZeroTrace.UI
{
    public class TutorialStep
    {
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public FrameworkElement? TargetElement { get; set; }
        public Action? OnBeforeShow { get; set; }
    }

    public class InteractiveTutorialManager
    {
        private readonly MainWindow _window;
        private readonly Canvas _overlayCanvas;
        private readonly Border _highlightBox;
        private readonly Border _tooltipCard;
        private readonly TextBlock _stepBadge;
        private readonly TextBlock _titleText;
        private readonly TextBlock _descText;
        private readonly Button _prevBtn;
        private readonly Button _nextBtn;
        private readonly List<TutorialStep> _steps;
        private int _currentIndex;

        public InteractiveTutorialManager(
            MainWindow window,
            Canvas overlayCanvas,
            Border highlightBox,
            Border tooltipCard,
            TextBlock stepBadge,
            TextBlock titleText,
            TextBlock descText,
            Button prevBtn,
            Button nextBtn,
            List<TutorialStep> steps)
        {
            _window = window;
            _overlayCanvas = overlayCanvas;
            _highlightBox = highlightBox;
            _tooltipCard = tooltipCard;
            _stepBadge = stepBadge;
            _titleText = titleText;
            _descText = descText;
            _prevBtn = prevBtn;
            _nextBtn = nextBtn;
            _steps = steps;
        }

        public void Start()
        {
            if (_steps.Count == 0) return;
            _currentIndex = 0;
            _overlayCanvas.Visibility = Visibility.Visible;
            ShowStep(_currentIndex);
        }

        public void Next()
        {
            if (_currentIndex < _steps.Count - 1)
            {
                _currentIndex++;
                ShowStep(_currentIndex);
            }
            else
            {
                Finish();
            }
        }

        public void Previous()
        {
            if (_currentIndex > 0)
            {
                _currentIndex--;
                ShowStep(_currentIndex);
            }
        }

        public void Finish()
        {
            _overlayCanvas.Visibility = Visibility.Collapsed;
        }

        private void ShowStep(int index)
        {
            var step = _steps[index];
            step.OnBeforeShow?.Invoke();

            _stepBadge.Text = $"ধাপ {index + 1} / {_steps.Count}";
            _titleText.Text = step.Title;
            _descText.Text = step.Description;

            _prevBtn.IsEnabled = index > 0;
            _nextBtn.Content = (index == _steps.Count - 1) ? "✔ শুরু করুন (Finish)" : "পরবর্তী (Next) ➔";

            _window.UpdateLayout();

            if (step.TargetElement != null && step.TargetElement.IsVisible && step.TargetElement.ActualWidth > 0)
            {
                Point elemInWindow = step.TargetElement.TransformToAncestor(_window).Transform(new Point(0, 0));
                Point overlayInWindow = _overlayCanvas.TransformToAncestor(_window).Transform(new Point(0, 0));

                double relX = elemInWindow.X - overlayInWindow.X;
                double relY = elemInWindow.Y - overlayInWindow.Y;

                double targetW = step.TargetElement.ActualWidth + 10;
                double targetH = step.TargetElement.ActualHeight + 10;
                double targetX = Math.Max(4, relX - 5);
                double targetY = Math.Max(4, relY - 5);

                _highlightBox.Visibility = Visibility.Visible;
                AnimateBox(_highlightBox, targetX, targetY, targetW, targetH);

                double cardW = 370;
                double cardX = Math.Min(Math.Max(16, targetX), Math.Max(16, _overlayCanvas.ActualWidth - cardW - 24));
                double cardY = (targetY + targetH + 225 < _overlayCanvas.ActualHeight)
                    ? targetY + targetH + 14
                    : Math.Max(16, targetY - 215);

                AnimatePosition(_tooltipCard, cardX, cardY);
            }
            else
            {
                _highlightBox.Visibility = Visibility.Collapsed;
                double centerX = Math.Max(20, (_overlayCanvas.ActualWidth - 370) / 2);
                double centerY = Math.Max(20, (_overlayCanvas.ActualHeight - 200) / 2);
                AnimatePosition(_tooltipCard, centerX, centerY);
            }
        }

        private static void AnimateBox(FrameworkElement elem, double toX, double toY, double toW, double toH)
        {
            var dur = TimeSpan.FromMilliseconds(260);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

            // NaN থাকলে আগে প্রাথমিক মান বসিয়ে নেওয়া যাতে DoubleAnimation ক্র্যাশ না করে
            if (double.IsNaN(Canvas.GetLeft(elem))) Canvas.SetLeft(elem, toX);
            if (double.IsNaN(Canvas.GetTop(elem))) Canvas.SetTop(elem, toY);
            if (double.IsNaN(elem.Width)) elem.Width = toW;
            if (double.IsNaN(elem.Height)) elem.Height = toH;

            elem.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(toX, dur) { EasingFunction = ease });
            elem.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(toY, dur) { EasingFunction = ease });
            elem.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(toW, dur) { EasingFunction = ease });
            elem.BeginAnimation(FrameworkElement.HeightProperty, new DoubleAnimation(toH, dur) { EasingFunction = ease });
        }

        private static void AnimatePosition(FrameworkElement elem, double toX, double toY)
        {
            var dur = TimeSpan.FromMilliseconds(260);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

            if (double.IsNaN(Canvas.GetLeft(elem))) Canvas.SetLeft(elem, toX);
            if (double.IsNaN(Canvas.GetTop(elem))) Canvas.SetTop(elem, toY);

            elem.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(toX, dur) { EasingFunction = ease });
            elem.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(toY, dur) { EasingFunction = ease });
        }
    }
}
