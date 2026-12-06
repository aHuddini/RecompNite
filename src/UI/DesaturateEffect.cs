using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace RecompNite.UI
{
    // Moves a picture part of the way to grey on the GPU (Desaturate.fx). For pictures only: an effect on an element
    // that holds text renders the text soft.
    public class DesaturateEffect : ShaderEffect
    {
        private static readonly PixelShader Shader = MakeShader();

        public static readonly DependencyProperty InputProperty =
            RegisterPixelShaderSamplerProperty("Input", typeof(DesaturateEffect), 0);

        public static readonly DependencyProperty AmountProperty = DependencyProperty.Register(
            nameof(Amount), typeof(double), typeof(DesaturateEffect), new UIPropertyMetadata(0.0, PixelShaderConstantCallback(0)));

        public Brush Input
        {
            get => (Brush)GetValue(InputProperty);
            set => SetValue(InputProperty, value);
        }

        // 0: as it is; 1: grey
        public double Amount
        {
            get => (double)GetValue(AmountProperty);
            set => SetValue(AmountProperty, value);
        }

        public DesaturateEffect()
        {
            PixelShader = Shader;
            UpdateShaderValue(InputProperty);
            UpdateShaderValue(AmountProperty);
        }

        private static PixelShader MakeShader()
        {
            var shader = new PixelShader { UriSource = new Uri("pack://application:,,,/RecompNite;component/UI/Desaturate.ps") };
            shader.Freeze();
            return shader;
        }
    }
}
