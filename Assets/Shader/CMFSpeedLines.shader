Shader "CMF/UI Speed Lines"
{
    // Zeichnet radiale Speed Lines vom Bildschirmrand Richtung Mitte.
    // Wird von CMFSpeedLines.cs auf ein Vollbild-RawImage gelegt und per _Intensity gesteuert.
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _Color ("Line Color", Color) = (1,1,1,1)
        _Intensity ("Intensity", Range(0,1)) = 0

        _InnerRadius ("Inner Radius (frei bleibende Mitte)", Range(0,1.5)) = 0.45
        _Softness ("Radial Softness", Range(0.01,1)) = 0.35

        _LineCount ("Line Count", Range(10,300)) = 90
        _LineThickness ("Line Thickness", Range(0.05,1)) = 0.45
        _LineSoftness ("Line Softness", Range(0,1)) = 0.5
        _LineDensity ("Line Density (Anteil aktiver Linien)", Range(0,1)) = 0.45

        _FlickerSpeed ("Flicker Speed", Float) = 14
        _ScrollSpeed ("Scroll Speed", Float) = 4
        _StreakAmount ("Streak Amount", Range(0,1)) = 0.5
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            fixed4 _Color;
            float _Intensity;
            float _InnerRadius;
            float _Softness;
            float _LineCount;
            float _LineThickness;
            float _LineSoftness;
            float _LineDensity;
            float _FlickerSpeed;
            float _ScrollSpeed;
            float _StreakAmount;

            v2f vert(appdata_t v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord;
                o.color = v.color * _Color;
                return o;
            }

            float hash(float n)
            {
                return frac(sin(n) * 43758.5453123);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // Bildschirm-Koordinaten, Seitenverhältnis ausgleichen -> Linien laufen kreisförmig zur Mitte
                float aspect = _ScreenParams.x / _ScreenParams.y;
                float2 p = (i.uv - 0.5) * 2.0;
                p.x *= aspect;

                float maxR = length(float2(aspect, 1.0));
                float rn = length(p) / maxR;                       // 0 = Mitte, 1 = Ecke
                float angle = atan2(p.y, p.x) / 6.2831853 + 0.5;   // 0..1 um die Mitte

                // Jede Linie = ein Winkel-Abschnitt mit eigener Zufallszahl
                float cell = angle * _LineCount;
                float id = floor(cell);
                float f = frac(cell) - 0.5;

                float tick = floor(_Time.y * _FlickerSpeed);
                float rnd = hash(id * 1.37 + tick * 7.13);
                float rnd2 = hash(id * 5.91 + 3.7 + tick * 2.11);

                float lineOn = step(1.0 - _LineDensity, rnd);

                float halfWidth = _LineThickness * (0.35 + 0.65 * rnd2) * 0.5;
                float edge = halfWidth * _LineSoftness + 0.0001;
                float lineMask = 1.0 - smoothstep(halfWidth - edge, halfWidth + edge, abs(f));

                // Linien beginnen unterschiedlich weit außen und werden zum Rand hin stärker
                float start = _InnerRadius + rnd2 * 0.2;
                float radial = smoothstep(start, start + _Softness, rn);

                // Streifen "rauschen" nach außen
                float streakPhase = frac(rn * 3.0 - _Time.y * _ScrollSpeed * 0.1 + rnd * 10.0);
                float streak = smoothstep(0.0, 0.25, streakPhase) * (1.0 - smoothstep(0.55, 1.0, streakPhase));
                float streakMix = lerp(1.0, streak, _StreakAmount);

                float alpha = lineMask * lineOn * radial * streakMix * _Intensity;

                fixed4 col = i.color;
                col.a *= saturate(alpha);
                return col;
            }
            ENDCG
        }
    }
}
