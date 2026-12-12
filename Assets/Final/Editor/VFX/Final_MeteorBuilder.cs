using System;
using System.Linq;
using UnityEditor;
using UnityEditor.VFX;
using UnityEditor.VFX.Block;
using UnityEngine;
using UnityEngine.VFX;

// [기말] 심화: VFX 별똥별 (Final_Meteor.vfx)
// S27 반딧불·먼지처럼 Simple Loop 템플릿에서 시작하지만, 블록 구성을 바꿔 다른 현상을 만듦
//   Spawn     : Constant Rate(계속 생김) → Single Burst(점괘 한 번에 3~6개가 한꺼번에), OnPlay 이벤트가 올 때마다 다시 터짐
//   Initialize: 하늘의 넓은 상자 안 무작위 위치, 수명 0.9~1.6초, 비스듬히 아래로 빠르게 날아가는 속도(무작위)
//               색은 푸른 흰빛 HDR, Scale Y를 크게 해 길쭉한 빛줄기로
//   Update    : 중력·Turbulence 없음 (곧게 날아감)
//   Output    : Orient Face Camera Plane → Along Velocity (날아가는 방향으로 늘어남), Additive,
//               알파는 빠르게 밝아졌다가 길게 사라짐
// 이 폴더의 어셈블리 이름은 VFX Graph의 internal 모델을 열어 주는 이름 중 하나 (S27과 겹치지 않게 -testable)
public static class Final_MeteorBuilder
{
    const string TemplatePath = "Packages/com.unity.visualeffectgraph/Editor/Templates/02_Simple_Loop.vfx";

    public static VisualEffectAsset Build(string path)
    {
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CopyAsset(TemplatePath, path);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        VFXGraph graph = VisualEffectResource.GetResourceAtPath(path).GetOrCreateGraph();

        VFXBasicSpawner spawn = graph.children.OfType<VFXBasicSpawner>().First();
        VFXBasicInitialize init = graph.children.OfType<VFXBasicInitialize>().First();
        VFXBasicUpdate update = graph.children.OfType<VFXBasicUpdate>().First();
        VFXContext output = graph.children.OfType<VFXContext>().First(c => c.contextType == VFXContextType.Output);

        // ── Spawn: Constant Rate 지우고 Single Burst (3~6개)
        foreach (VFXBlock b in spawn.children.OfType<VFXBlock>().ToList())
            spawn.RemoveChild(b);
        VFXSpawnerBurst burst = ScriptableObject.CreateInstance<VFXSpawnerBurst>();
        burst.SetSettingValue("repeat", VFXSpawnerBurst.RepeatMode.Single);
        burst.SetSettingValue("spawnMode", VFXSpawnerBurst.RandomMode.Random);
        spawn.AddChild(burst);
        SetSlot(burst, "Count", new Vector2(3f, 6f));
        SetSlot(burst, "Delay", 0f);

        // ── Initialize: 템플릿 블록을 지우고 새로 구성
        init.space = VFXSpace.Local;
        init.SetSettingValue("capacity", 64u);
        init.SetSettingValue("boundsMode", BoundsSettingMode.Manual);
        SetSlot(init, "bounds", new AABox { center = new Vector3(-6f, -3f, 0f), size = new Vector3(50f, 20f, 20f) });
        foreach (VFXBlock b in init.children.OfType<VFXBlock>().ToList())
            init.RemoveChild(b);

        SetAttribute lifetime = Attr(init, "lifetime", RandomMode.Uniform);
        SetSlot(lifetime, "A", 0.9f);
        SetSlot(lifetime, "B", 1.6f);

        // 위치: 하늘의 넓은 상자 (이 이펙트 오브젝트 기준)
        SetAttribute position = Attr(init, "position", RandomMode.PerComponent);
        SetSlot(position, "A", new Position { position = new Vector3(-10f, -2f, -6f) });
        SetSlot(position, "B", new Position { position = new Vector3(12f, 3f, 6f) });

        // 속도: 왼쪽 아래로 비스듬히, 빠르게 (초속 14~22 m)
        SetAttribute velocity = Attr(init, "velocity", RandomMode.PerComponent);
        SetSlot(velocity, "A", new Vector { vector = new Vector3(-22f, -9f, -2f) });
        SetSlot(velocity, "B", new Vector { vector = new Vector3(-14f, -5f, 2f) });

        SetAttribute size = Attr(init, "size", RandomMode.Uniform);
        SetSlot(size, "A", 0.12f);
        SetSlot(size, "B", 0.2f);

        // 길쭉하게: Scale Y (날아가는 방향)만 크게
        SetAttribute scaleY = ScriptableObject.CreateInstance<SetAttribute>();
        scaleY.SetSettingValue("attribute", "scale");
        scaleY.SetSettingValue("channels", VariadicChannelOptions.Y);
        init.AddChild(scaleY);
        scaleY.inputSlots[0].value = 14f;

        // 푸른 흰빛 HDR (밝기 ×6)
        SetAttribute color = Attr(init, "color", RandomMode.Off);
        Color hdr = new Color(0.75f, 0.85f, 1f).linear * 6f;
        color.inputSlots[0].value = new Vector3(hdr.r, hdr.g, hdr.b);

        // ── Update: 중력·끌림 등 템플릿 블록 모두 끔 → 곧게 날아감
        foreach (VFXBlock b in update.children.OfType<VFXBlock>())
            b.activationSlot.value = false;

        // ── Output: 날아가는 방향으로 눕힘, 더하기 섞기, 크기 곡선 끔, 알파 0 → 1(10%) → 0
        output.SetSettingValue("blendMode", VFXAbstractRenderedOutput.BlendMode.Additive);
        Orient orient = output.children.OfType<Orient>().FirstOrDefault();
        if (orient == null)
        {
            orient = ScriptableObject.CreateInstance<Orient>();
            output.AddChild(orient, 0);
        }
        orient.SetSettingValue("mode", Orient.Mode.AlongVelocity);
        foreach (AttributeFromCurve c in output.children.OfType<AttributeFromCurve>().Where(c => c.attribute == "size"))
            c.activationSlot.value = false;
        AttributeFromCurve colorOverLife = output.children.OfType<AttributeFromCurve>().First(b => b.attribute == "color");
        Gradient g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0.6f, 0.5f), new GradientAlphaKey(0f, 1f) });
        SetSlot(colorOverLife, "Color", g);

        VFXContext initCtx = init;
        output.position = initCtx.position + new Vector2(480f, 0f);
        graph.SetExpressionGraphDirty();
        graph.GetResource().WriteAssetWithSubAssets();
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        Dump(graph, path);
        return AssetDatabase.LoadAssetAtPath<VisualEffectAsset>(path);
    }

    static SetAttribute Attr(VFXContext context, string attribute, RandomMode random)
    {
        SetAttribute a = ScriptableObject.CreateInstance<SetAttribute>();
        a.SetSettingValue("attribute", attribute);
        a.SetSettingValue("Random", random);
        context.AddChild(a);
        return a;
    }

    static void SetSlot(IVFXSlotContainer model, string name, object value)
    {
        VFXSlot slot = model.inputSlots.FirstOrDefault(s => string.Equals(s.property.name, name, StringComparison.OrdinalIgnoreCase));
        if (slot == null)
            throw new Exception($"[Final] {((VFXModel)model).name}에 {name} 칸이 없음: {string.Join(", ", model.inputSlots.Select(s => s.property.name))}");
        slot.value = value;
    }

    static void Dump(VFXGraph graph, string path)
    {
        var sb = new System.Text.StringBuilder($"[Final] {path}\n");
        foreach (VFXContext c in graph.children.OfType<VFXContext>())
        {
            sb.AppendLine($"  {c.GetType().Name}");
            foreach (VFXBlock b in c.children.OfType<VFXBlock>())
            {
                sb.AppendLine($"    {(b.enabled ? "[x]" : "[ ]")} {b.name}");
                foreach (VFXSlot s in b.inputSlots)
                    sb.AppendLine($"       · {s.property.name} = {s.value}");
            }
        }
        Debug.Log(sb.ToString());
    }
}
