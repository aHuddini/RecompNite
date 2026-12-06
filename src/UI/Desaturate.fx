// The Recomps view's muted covers: the picture moved Amount of the way to its own grey (0 = as it is, 1 = grey).
// Compiled by hand, and the .ps committed beside it: fxc /T ps_2_0 /E main /Fo Desaturate.ps Desaturate.fx
sampler2D input : register(s0);
float amount : register(c0);

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float4 color = tex2D(input, uv);
    float grey = dot(color.rgb, float3(0.299, 0.587, 0.114));
    color.rgb = lerp(color.rgb, float3(grey, grey, grey), amount);
    return color;
}
