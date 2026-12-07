using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Graphing;
using UnityEditor.Rendering.Universal.ShaderGraph;
using UnityEditor.ShaderGraph;
using UnityEditor.ShaderGraph.Internal;
using UnityEngine;

// S25 Shader Graph 4개를 슬라이드 그래프대로 만들어 .shadergraph로 저장함.
// (Shader Graph 창에서 노드를 하나씩 놓고 선을 잇는 일을 코드로 함. 만든 그래프는 창에서 열어 그대로 고칠 수 있음)
//
//  S25_SG_Shield          : S24 물결 실드 = 테두리(Fresnel) + 흐르는 물(Simple Noise) + 충격파 링(①~⑤), Alpha = Opacity
//  S25_SG_Shield_MissionA : Alpha = Saturate(Opacity + 테두리 Fresnel) → Opacity 0이어도 테두리만 남음
//  S25_SG_Shield_MissionB : 링 띠 × (1 − Saturate((Time − ImpactTime) / RingFadeTime)) → 번지며 옅어지다 사라짐
//  S25_SG_Puddle          : URP Decal. 가운데 거리 + 노이즈 → Smoothstep(0.3, 0.45) → One Minus → Alpha/MAOS Alpha
//
// 이 폴더의 어셈블리 이름(Unity.VisualEffectGraph.EditorTests)은 Shader Graph와 URP 에디터가 둘 다
// internal 클래스(GraphData, 노드, UniversalTarget)를 열어 주는 이름이라 씀.
public static class S25GraphBuilder
{
    public enum Shield { Original, MissionA, MissionB }

    // ───────────── 물결 실드 ─────────────
    public static void BuildShield(string path, Shield variant)
    {
        var target = new UniversalTarget();
        target.TrySetActiveSubTarget(typeof(UniversalUnlitSubTarget));
        target.surfaceType = SurfaceType.Transparent;
        target.alphaMode = AlphaMode.Alpha;
        target.renderFace = RenderFace.Front;

        var g = new G(target, new[]
        {
            BlockFields.VertexDescription.Position, BlockFields.VertexDescription.Normal, BlockFields.VertexDescription.Tangent,
            BlockFields.SurfaceDescription.BaseColor, BlockFields.SurfaceDescription.Alpha,
        });

        // 프로퍼티 (Reference 이름은 스크립트와 맞춰야 함: _ImpactPosition, _ImpactTime)
        var edgeColor = g.Color("EdgeColor", "_EdgeColor", new Color(0.25f, 0.85f, 1.6f, 1f), hdr: true);
        var edgePower = g.Float("EdgePower", "_EdgePower", 3f);
        var waterColor = g.Color("WaterColor", "_WaterColor", new Color(0.05f, 0.35f, 0.6f, 1f), hdr: false);
        var flowSpeed = g.Float("FlowSpeed", "_FlowSpeed", 0.08f);
        var noiseScale = g.Float("NoiseScale", "_NoiseScale", 18f);
        var opacity = g.Float("Opacity", "_Opacity", 0.45f, slider: new Vector2(0f, 1f));
        var impactPos = g.Vector3("ImpactPosition", "_ImpactPosition", Vector3.zero);
        var impactTime = g.Float("ImpactTime", "_ImpactTime", -1000f);
        var waveSpeed = g.Float("WaveSpeed", "_WaveSpeed", 1.2f);
        var waveWidth = g.Float("WaveWidth", "_WaveWidth", 0.1f);
        var impactColor = g.Color("ImpactColor", "_ImpactColor", new Color(1.8f, 1.2f, 0.35f, 1f), hdr: true);
        ShaderInput fadeTime = variant == Shield.MissionB ? g.Float("RingFadeTime", "_RingFadeTime", 1.6f) : null;

        // ── 테두리: Fresnel(EdgePower) × EdgeColor
        var fresnel = g.Node<FresnelNode>(-1500, -520);
        g.Link(g.Prop(edgePower, -1720, -440), 0, fresnel, 2);
        var edgeMul = g.Node<MultiplyNode>(-1200, -520);
        g.Link(fresnel, 3, edgeMul, 0);
        g.Link(g.Prop(edgeColor, -1420, -380), 0, edgeMul, 1);

        // ── 흐르는 물: UV + Time × FlowSpeed → Simple Noise(NoiseScale) × WaterColor
        var time = g.Node<TimeNode>(-2100, -220);
        var flowMul = g.Node<MultiplyNode>(-1880, -220);
        g.Link(time, 0, flowMul, 0);
        g.Link(g.Prop(flowSpeed, -2080, -80), 0, flowMul, 1);
        var tiling = g.Node<TilingAndOffsetNode>(-1660, -260);
        g.Link(flowMul, 2, tiling, 2);
        var noise = g.Node<NoiseNode>(-1420, -260);
        g.Link(tiling, 3, noise, 0);
        g.Link(g.Prop(noiseScale, -1620, -100), 0, noise, 1);
        var waterMul = g.Node<MultiplyNode>(-1200, -260);
        g.Link(noise, 2, waterMul, 0);
        g.Link(g.Prop(waterColor, -1420, -60), 0, waterMul, 1);

        var shieldAdd = g.Node<AddNode>(-960, -400);   // 테두리 + 물
        g.Link(edgeMul, 2, shieldAdd, 0);
        g.Link(waterMul, 2, shieldAdd, 1);

        // ── 충격파 링 ① 충격 지점까지의 거리 d
        var position = g.Node<PositionNode>(-2100, 140);
        SetField(position, "m_Space", CoordinateSpace.World);
        var distance = g.Node<DistanceNode>(-1880, 80);
        g.Link(g.Prop(impactPos, -2100, 60), 0, distance, 0);
        g.Link(position, 0, distance, 1);

        // ② 링 반지름 r = (Time − ImpactTime) × WaveSpeed
        var time2 = g.Node<TimeNode>(-2100, 320);
        var elapsed = g.Node<SubtractNode>(-1880, 320);
        g.Link(time2, 0, elapsed, 0);
        g.Link(g.Prop(impactTime, -2100, 480), 0, elapsed, 1);
        var radius = g.Node<MultiplyNode>(-1660, 320);
        g.Link(elapsed, 2, radius, 0);
        g.Link(g.Prop(waveSpeed, -1880, 460), 0, radius, 1);

        // ③ 링 선까지의 거리 |d − r|
        var dMinusR = g.Node<SubtractNode>(-1420, 160);
        g.Link(distance, 2, dMinusR, 0);
        g.Link(radius, 2, dMinusR, 1);
        var abs = g.Node<AbsoluteNode>(-1200, 160);
        g.Link(dMinusR, 2, abs, 0);

        // ④ 링 띠: Smoothstep(0.02, WaveWidth) → One Minus
        var smooth = g.Node<SmoothstepNode>(-980, 140);
        g.Set(smooth, 0, 0.02f);
        g.Link(g.Prop(waveWidth, -1200, 280), 0, smooth, 1);
        g.Link(abs, 1, smooth, 2);
        var band = g.Node<OneMinusNode>(-760, 140);
        g.Link(smooth, 3, band, 0);
        AbstractMaterialNode ring = band;

        if (variant == Shield.MissionB)
        {
            // 미션 B: 클릭 후 지난 시간 / RingFadeTime → 0~1로 자름 → 뒤집어 1에서 0으로 줄어드는 값 → 띠에 곱함
            var age = g.Node<DivideNode>(-1420, 420);
            g.Link(elapsed, 2, age, 0);
            g.Link(g.Prop(fadeTime, -1660, 520), 0, age, 1);
            var ageSat = g.Node<SaturateNode>(-1200, 420);
            g.Link(age, 2, ageSat, 0);
            var fade = g.Node<OneMinusNode>(-980, 420);
            g.Link(ageSat, 1, fade, 0);
            var faded = g.Node<MultiplyNode>(-560, 220);
            g.Link(band, 1, faded, 0);
            g.Link(fade, 1, faded, 1);
            ring = faded;
        }

        // ⑤ 색 입혀 실드에 더하기
        var ringMul = g.Node<MultiplyNode>(-360, 140);
        g.Link(ring, ring is OneMinusNode ? 1 : 2, ringMul, 0);
        g.Link(g.Prop(impactColor, -580, 360), 0, ringMul, 1);
        var finalAdd = g.Node<AddNode>(-160, -100);
        g.Link(ringMul, 2, finalAdd, 0);
        g.Link(shieldAdd, 2, finalAdd, 1);
        g.Link(finalAdd, 2, g.Block("SurfaceDescription.BaseColor"), 0);

        // Alpha
        var opacityNode = g.Prop(opacity, -400, 420);
        if (variant == Shield.MissionA)
        {
            // 미션 A: 테두리 값(Fresnel: 가장자리 1, 가운데 0)을 Opacity에 더해 0~1로 자름
            var alphaAdd = g.Node<AddNode>(-360, 520);
            g.Link(opacityNode, 0, alphaAdd, 0);
            g.Link(fresnel, 3, alphaAdd, 1);
            var alphaSat = g.Node<SaturateNode>(-160, 520);
            g.Link(alphaAdd, 2, alphaSat, 0);
            g.Link(alphaSat, 1, g.Block("SurfaceDescription.Alpha"), 0);
        }
        else
        {
            g.Link(opacityNode, 0, g.Block("SurfaceDescription.Alpha"), 0);
        }

        g.Save(path, "CG");
    }

    // ───────────── 물웅덩이 데칼 ─────────────
    public static void BuildPuddle(string path)
    {
        var target = new UniversalTarget();
        target.TrySetActiveSubTarget(typeof(UniversalDecalSubTarget));
        var decal = target.activeSubTarget;
        // Graph Settings: Affect BaseColor, Affect MAOS 켬 / Normal은 끔
        object data = decal.GetType().GetProperty("decalData", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(decal);
        SetField(data, "affectsAlbedo", true);
        SetField(data, "affectsMAOS", true);
        SetField(data, "affectsNormal", false);
        SetField(data, "affectsNormalBlend", false);

        var g = new G(target, new[]
        {
            BlockFields.VertexDescription.Position, BlockFields.VertexDescription.Normal, BlockFields.VertexDescription.Tangent,
            BlockFields.SurfaceDescription.BaseColor, BlockFields.SurfaceDescription.Alpha,
            BlockFields.SurfaceDescription.Metallic, BlockFields.SurfaceDescription.Occlusion,
            BlockFields.SurfaceDescription.Smoothness, UniversalBlockFields.SurfaceDescription.MAOSAlpha,
        });

        var puddleColor = g.Color("PuddleColor", "_PuddleColor", new Color(0.1f, 0.1f, 0.1f, 1f), hdr: false);
        var metallic = g.Float("Metallic", "_Metallic", 0f, slider: new Vector2(0f, 1f));
        var smoothness = g.Float("Smoothness", "_Smoothness", 0.97f, slider: new Vector2(0f, 1f));
        var noiseScale = g.Float("NoiseScale", "_NoiseScale", 8f);
        var edgeNoise = g.Float("EdgeNoise", "_EdgeNoise", 0.15f);

        // ① 가운데에서의 거리
        var tiling = g.Node<TilingAndOffsetNode>(-1500, 120);
        var distance = g.Node<DistanceNode>(-1000, 120);
        g.Link(tiling, 3, distance, 0);
        g.Set(distance, 1, 0.5f, 0.5f);

        // ② 노이즈로 가장자리 흔들기: Simple Noise − 0.5 → × 0.15 → 거리에 더함
        var noise = g.Node<NoiseNode>(-1500, -160);
        g.Link(g.Prop(noiseScale, -1720, -80), 0, noise, 1);
        var sub = g.Node<SubtractNode>(-1260, -160);
        g.Link(noise, 2, sub, 0);
        g.Set(sub, 1, 0.5f);
        var mul = g.Node<MultiplyNode>(-1000, -160);
        g.Link(sub, 2, mul, 0);
        g.Link(g.Prop(edgeNoise, -1220, -20), 0, mul, 1);
        var add = g.Node<AddNode>(-760, -40);
        g.Link(mul, 2, add, 0);
        g.Link(distance, 2, add, 1);

        // ③ 웅덩이 모양 자르기: Smoothstep(0.3, 0.45) → One Minus
        var smooth = g.Node<SmoothstepNode>(-540, -40);
        g.Set(smooth, 0, 0.3f);
        g.Set(smooth, 1, 0.45f);
        g.Link(add, 2, smooth, 2);
        var mask = g.Node<OneMinusNode>(-320, -40);
        g.Link(smooth, 3, mask, 0);

        // ④ 젖은 표면 성질
        g.Link(g.Prop(puddleColor, -320, -220), 0, g.Block("SurfaceDescription.BaseColor"), 0);
        g.Link(mask, 1, g.Block("SurfaceDescription.Alpha"), 0);
        g.Link(g.Prop(metallic, -320, 120), 0, g.Block("SurfaceDescription.Metallic"), 0);
        g.Set(g.Block("SurfaceDescription.Occlusion"), 0, 1f);
        g.Link(g.Prop(smoothness, -320, 220), 0, g.Block("SurfaceDescription.Smoothness"), 0);
        g.Link(mask, 1, g.Block("SurfaceDescription.MAOSAlpha"), 0);

        g.Save(path, "CG");
    }

    // ───────────── 도우미 ─────────────
    static void SetField(object obj, string name, object value)
    {
        Type t = obj.GetType();
        FieldInfo f = null;
        while (t != null && f == null)
        {
            f = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            t = t.BaseType;
        }
        if (f == null) throw new Exception($"[S25] {obj.GetType().Name}에 {name} 필드가 없음");
        f.SetValue(obj, value);
    }

    class G
    {
        readonly GraphData graph;
        readonly CategoryData category;

        public G(Target target, BlockFieldDescriptor[] blocks)
        {
            graph = new GraphData();
            graph.AddContexts();
            graph.InitializeOutputs(new[] { target }, blocks);
            category = CategoryData.DefaultCategory();
            graph.AddCategory(category);
        }

        public T Node<T>(float x, float y) where T : AbstractMaterialNode, new()
        {
            var n = new T();
            n.drawState = new DrawState { position = new Rect(x, y, 0, 0), expanded = true };
            graph.AddNode(n);
            return n;
        }

        public void Link(AbstractMaterialNode from, int fromSlot, AbstractMaterialNode to, int toSlot)
        {
            var e = graph.Connect(from.GetSlotReference(fromSlot), to.GetSlotReference(toSlot));
            if (e == null)
                throw new Exception($"[S25] 연결 실패: {from.name}.{fromSlot} → {to.name}.{toSlot}");
        }

        public BlockNode Block(string descriptorPath)
        {
            BlockNode b = graph.GetNodes<BlockNode>().FirstOrDefault(n => n.descriptor != null &&
                $"{n.descriptor.tag}.{n.descriptor.name}" == descriptorPath);
            if (b == null)
                throw new Exception($"[S25] 블록 없음: {descriptorPath} / 있는 것: " +
                    string.Join(", ", graph.GetNodes<BlockNode>().Select(n => $"{n.descriptor?.tag}.{n.descriptor?.name}")));
            return b;
        }

        // 입력 칸에 상수 넣기 (선이 안 이어진 칸)
        public void Set(AbstractMaterialNode n, int slotId, float x, float y = float.NaN)
        {
            if (float.IsNaN(y)) y = x;
            MaterialSlot s = n.FindSlot<MaterialSlot>(slotId);
            switch (s)
            {
                case DynamicVectorMaterialSlot d: d.value = new Vector4(x, y, x, x); break;
                case Vector1MaterialSlot v1: v1.value = x; break;
                case Vector2MaterialSlot v2: v2.value = new Vector2(x, y); break;
                default: throw new Exception($"[S25] {n.name}.{slotId} 칸 종류 {s?.GetType().Name} 은 지원 안 함");
            }
        }

        public PropertyNode Prop(ShaderInput input, float x, float y)
        {
            var n = Node<PropertyNode>(x, y);
            n.property = (AbstractShaderProperty)input;
            return n;
        }

        void Add(ShaderInput p, string displayName, string reference)
        {
            p.displayName = displayName;
            graph.AddGraphInput(p);
            p.SetReferenceNameAndSanitizeForGraph(graph, reference);
            category.InsertItemIntoCategory(p);
        }

        public ShaderInput Float(string name, string reference, float value, Vector2? slider = null)
        {
            var p = new Vector1ShaderProperty { value = value };
            if (slider.HasValue)
            {
                p.floatType = FloatType.Slider;
                p.rangeValues = slider.Value;
            }
            Add(p, name, reference);
            return p;
        }

        public ShaderInput Color(string name, string reference, Color value, bool hdr)
        {
            var p = new ColorShaderProperty { value = value, colorMode = hdr ? ColorMode.HDR : ColorMode.Default };
            Add(p, name, reference);
            return p;
        }

        public ShaderInput Vector3(string name, string reference, Vector3 value)
        {
            var p = new Vector3ShaderProperty { value = new Vector4(value.x, value.y, value.z, 0f) };
            Add(p, name, reference);
            return p;
        }

        public void Save(string path, string menuPath)
        {
            graph.path = menuPath;
            graph.ValidateGraph();
            FileUtilities.WriteShaderGraphToDisk(path, graph);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            if (shader == null)
                throw new Exception($"[S25] 셰이더 임포트 실패: {path}");
            var messages = ShaderUtil.GetShaderMessages(shader);
            foreach (var m in messages)
                Debug.Log($"[S25] {path} 셰이더 메시지: {m.severity} {m.message}");
            Debug.Log($"[S25] 그래프 저장: {path} → {shader.name} (오류 {ShaderUtil.ShaderHasError(shader)})");
        }
    }
}
