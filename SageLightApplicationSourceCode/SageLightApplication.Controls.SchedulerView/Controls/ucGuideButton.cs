using System;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using SageLightApplication.Controls.SchedulerView.Utility;

namespace SageLightApplication.Controls.SchedulerView
{
    public class ucGuideButton : Button
    {
        #region Dependency Variables
        private static readonly DependencyProperty ButtonTypeProperty = DependencyProperty.Register("ButtonType", typeof(GuideButtonType), typeof(ucGuideButton), new PropertyMetadata(GuideButtonType.Day, new PropertyChangedCallback(ButtonType_Changed)));
        private static readonly DependencyProperty ButtonTextProperty = DependencyProperty.Register("ButtonText", typeof(string), typeof(ucGuideButton), new PropertyMetadata("Day"));
        private static readonly DependencyProperty Background_BackgroundBrushProperty = DependencyProperty.Register("Background_BackgroundBrush", typeof(Brush), typeof(ucGuideButton), new PropertyMetadata(new SolidColorBrush(Colors.White), new PropertyChangedCallback(Background_BackgroundBrush_Changed)));
        private static readonly DependencyProperty Background_BorderBrushProperty = DependencyProperty.Register("Background_BorderBrush", typeof(Brush), typeof(ucGuideButton), new PropertyMetadata(new SolidColorBrush(Colors.Black), new PropertyChangedCallback(Background_BorderBrush_Changed)));
        private static readonly DependencyProperty Background_BorderThicknessProperty = DependencyProperty.Register("Background_BorderThickness", typeof(Thickness), typeof(ucGuideButton), new PropertyMetadata(new Thickness(0, 1, 1, 1), new PropertyChangedCallback(Background_BorderThickness_Changed)));
        private static readonly DependencyProperty HoverBrushProperty = DependencyProperty.Register("HoverBrush", typeof(Brush), typeof(ucGuideButton), new PropertyMetadata(new SolidColorBrush(Colors.Orange), new PropertyChangedCallback(HoverBrush_Changed)));
        private static readonly DependencyProperty SelectedBrushProperty = DependencyProperty.Register("SelectedBrush", typeof(Brush), typeof(ucGuideButton), new PropertyMetadata(new SolidColorBrush(Colors.Yellow), new PropertyChangedCallback(SelectedBrush_Changed)));
        private static readonly DependencyProperty NormalBrushProperty = DependencyProperty.Register("NormalBrush", typeof(Brush), typeof(ucGuideButton), new PropertyMetadata(new SolidColorBrush(Colors.White), new PropertyChangedCallback(NormalBrush_Changed)));
        private static readonly DependencyProperty Background_AnimationBrushProperty = DependencyProperty.Register("Background_AnimationBrush", typeof(Brush), typeof(ucGuideButton), new PropertyMetadata(new SolidColorBrush(Colors.White), new PropertyChangedCallback(Background_AnimationBrush_Changed)));
        private static readonly DependencyProperty Background_AnimationOpacityProperty = DependencyProperty.Register("Background_AnimationOpacity", typeof(Double), typeof(ucGuideButton), new PropertyMetadata(0D, new PropertyChangedCallback(Background_AnimationOpacity_Changed)));
        private static readonly DependencyProperty Background_BackgroundGradientActiveProperty = DependencyProperty.Register("Background_BackgroundGradientActive", typeof(Brush), typeof(ucGuideButton), new PropertyMetadata(new SolidColorBrush(Colors.Black), new PropertyChangedCallback(Background_BackgroundGradientActive_Changed)));
        #endregion

        #region Dependency Properties
        public GuideButtonType ButtonType
        {
            get { return (GuideButtonType)this.GetValue(ButtonTypeProperty); }
            set { this.SetValue(ButtonTypeProperty, value); }
        }
        public string ButtonText
        {
            get { return this.GetValue(ButtonTextProperty).ToString(); }
            set { this.SetValue(ButtonTextProperty, value); }
        }
        public Brush Background_BackgroundBrush
        {
            get { return (Brush)GetValue(Background_BackgroundBrushProperty); }
            set { SetValue(Background_BackgroundBrushProperty, value); }
        }
        public Brush Background_BorderBrush
        {
            get { return (Brush)GetValue(Background_BorderBrushProperty); }
            set { SetValue(Background_BorderBrushProperty, value); }
        }
        public Thickness Background_BorderThickness
        {
            get { return (Thickness)GetValue(Background_BorderThicknessProperty); }
            set { SetValue(Background_BorderThicknessProperty, value); }
        }
        public Brush HoverBrush
        {
            get { return (Brush)GetValue(HoverBrushProperty); }
            set { SetValue(HoverBrushProperty, value); }
        }
        public Brush SelectedBrush
        {
            get { return (Brush)GetValue(SelectedBrushProperty); }
            set { SetValue(SelectedBrushProperty, value); }
        }
        public Brush NormalBrush
        {
            get { return (Brush)GetValue(NormalBrushProperty); }
            set { SetValue(NormalBrushProperty, value); }
        }
        public Brush Background_AnimationBrush
        {
            get { return (Brush)GetValue(Background_AnimationBrushProperty); }
            set { SetValue(Background_AnimationBrushProperty, value); }
        }
        public Double Background_AnimationOpacity
        {
            get { return (Double)GetValue(Background_AnimationOpacityProperty); }
            set { SetValue(Background_AnimationOpacityProperty, value); }
        }
        public Brush Background_BackgroundGradientActive
        {
            get { return (Brush)GetValue(Background_BackgroundGradientActiveProperty); }
            set { SetValue(Background_BackgroundGradientActiveProperty, value); }
        }
        #endregion

        #region Dependency Events
        #region ButtonType_Changed
        private static void ButtonType_Changed(DependencyObject obj, DependencyPropertyChangedEventArgs e)
        {
            (obj as ucGuideButton).OnButtonType_Changed(e);
        }
        #endregion

        #region Background_BackgroundBrush_Changed
        private static void Background_BackgroundBrush_Changed(DependencyObject obj, DependencyPropertyChangedEventArgs e)
        {
            (obj as ucGuideButton).OnBackground_BackgroundBrush_Changed(e);
        }
        #endregion

        #region Background_BorderBrush_Changed
        private static void Background_BorderBrush_Changed(DependencyObject obj, DependencyPropertyChangedEventArgs e)
        {
            (obj as ucGuideButton).OnBackground_BorderBrush_Changed(e);
        }
        #endregion

        #region Background_BorderThickness_Changed
        private static void Background_BorderThickness_Changed(DependencyObject obj, DependencyPropertyChangedEventArgs e)
        {
            (obj as ucGuideButton).OnBackground_BorderThickness_Changed(e);
        }
        #endregion

        #region HoverBrush_Changed
        private static void HoverBrush_Changed(DependencyObject obj, DependencyPropertyChangedEventArgs e)
        {
            (obj as ucGuideButton).OnHoverBrush_Changed(e);
        }
        #endregion

        #region SelectedBrush_Changed
        private static void SelectedBrush_Changed(DependencyObject obj, DependencyPropertyChangedEventArgs e)
        {
            (obj as ucGuideButton).OnSelectedBrush_Changed(e);
        }
        #endregion

        #region NormalBrush_Changed
        private static void NormalBrush_Changed(DependencyObject obj, DependencyPropertyChangedEventArgs e)
        {
            (obj as ucGuideButton).OnNormalBrush_Changed(e);
        }
        #endregion

        #region Background_AnimationBrush_Changed
        private static void Background_AnimationBrush_Changed(DependencyObject obj, DependencyPropertyChangedEventArgs e)
        {
            (obj as ucGuideButton).OnBackground_AnimationBrush_Changed(e);
        }
        #endregion

        #region Background_AnimationOpacity_Changed
        private static void Background_AnimationOpacity_Changed(DependencyObject obj, DependencyPropertyChangedEventArgs e)
        {
            (obj as ucGuideButton).OnBackground_AnimationOpacity_Changed(e);
        }
        #endregion

        #region Background_BackgroundGradientActive_Changed
        private static void Background_BackgroundGradientActive_Changed(DependencyObject obj, DependencyPropertyChangedEventArgs e)
        {
            (obj as ucGuideButton).OnBackground_BackgroundGradientActive_Changed(e);
        }
        #endregion
        #endregion

        #region Dependency Methods
        #region OnButtonType_Changed
        protected void OnButtonType_Changed(DependencyPropertyChangedEventArgs e)
        {
            ButtonText = e.NewValue.ToString();
        }
        #endregion

        #region OnBackground_AnimationBrush_Changed
        protected void OnBackground_AnimationBrush_Changed(DependencyPropertyChangedEventArgs e)
        {
            Background_AnimationBrush = (Brush)e.NewValue;
        }
        #endregion

        #region OnNormalBrush_Changed
        protected void OnNormalBrush_Changed(DependencyPropertyChangedEventArgs e)
        {
            NormalBrush = (Brush)e.NewValue;
        }
        #endregion

        #region OnSelectedBrush_Changed
        protected void OnSelectedBrush_Changed(DependencyPropertyChangedEventArgs e)
        {
            SelectedBrush = (Brush)e.NewValue;
        }
        #endregion

        #region OnHoverBrush_Changed
        protected void OnHoverBrush_Changed(DependencyPropertyChangedEventArgs e)
        {
            HoverBrush = (Brush)e.NewValue;
        }
        #endregion

        #region OnBackground_BorderThickness_Changed
        protected void OnBackground_BorderThickness_Changed(DependencyPropertyChangedEventArgs e)
        {
            Background_BorderThickness = (Thickness)e.NewValue;
        }
        #endregion

        #region OnBackground_BorderBrush_Changed
        protected void OnBackground_BorderBrush_Changed(DependencyPropertyChangedEventArgs e)
        {
            Background_BorderBrush = (Brush)e.NewValue;
        }
        #endregion

        #region OnBackground_BackgroundBrush_Changed
        protected void OnBackground_BackgroundBrush_Changed(DependencyPropertyChangedEventArgs e)
        {
            Background_BackgroundBrush = (Brush)e.NewValue;
        }
        #endregion

        #region OnBackground_AnimationOpacity_Changed
        protected void OnBackground_AnimationOpacity_Changed(DependencyPropertyChangedEventArgs e)
        {
            Background_AnimationOpacity = (Double)e.NewValue;
        }
        #endregion

        #region OnBackground_BackgroundGradientActive_Changed
        protected void OnBackground_BackgroundGradientActive_Changed(DependencyPropertyChangedEventArgs e)
        {
            Background_BackgroundGradientActive = (Brush)e.NewValue;
        }
        #endregion
        #endregion

        #region Variables
        private bool _ButtonIsPressed = false;
        private GuideButtonState State = GuideButtonState.Normal;
        #endregion

        #region Properties
        public bool ButtonIsPressed
        {
            get { return _ButtonIsPressed; }
            set
            {
                _ButtonIsPressed = value;
                IsPressed = _ButtonIsPressed;

                if (_ButtonIsPressed)
                    State = GuideButtonState.Pressed;
                else
                    State = GuideButtonState.Normal;

                UpdateVisualState();
            }
        }
        #endregion

        #region Constructor
        public ucGuideButton()
        {
            DefaultStyleKey = typeof(ucGuideButton);

            this.Loaded += new RoutedEventHandler(ucGuideButton_Loaded);
        }
        #endregion

        #region Events
        #region ucGuideButton_Loaded
        private void ucGuideButton_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateVisualState();
        }
        #endregion

        #region OnMouseEnter
        protected override void OnMouseEnter(MouseEventArgs e)
        {
            State = GuideButtonState.MouseEnter;
            UpdateVisualState();
        }
        #endregion

        #region OnMouseLeave
        protected override void OnMouseLeave(MouseEventArgs e)
        {
            if (ButtonIsPressed)
                State = GuideButtonState.Pressed;
            else
                State = GuideButtonState.Normal;

            UpdateVisualState();
        }
        #endregion

        #region OnClick
        protected override void OnClick()
        {
            ButtonIsPressed = !ButtonIsPressed;

            if (ButtonIsPressed)
                State = GuideButtonState.Pressed;
            else
                State = GuideButtonState.Normal;

            base.OnClick();
        }
        #endregion
        #endregion

        #region Methods
        #region UpdateVisualState
        private void UpdateVisualState()
        {
            switch (State)
            {
                case GuideButtonState.MouseEnter:
                    Background_AnimationOpacity = 100;
                    Background_BackgroundGradientActive = HoverBrush;
                    break;
                case GuideButtonState.Normal:
                    Background_AnimationOpacity = 0;
                    Background_BackgroundGradientActive = NormalBrush;
                    break;
                case GuideButtonState.Pressed:
                    Background_AnimationOpacity = 100;
                    Background_BackgroundGradientActive = SelectedBrush;
                    break;
            }
        }
        #endregion
        #endregion
    }
}