using Assets.Scripts.DE.Client.Asset;
using Assets.Scripts.DE.Client.Editor.Build;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;

namespace Assets.Scripts.DE.Client.Editor.Asset
{
    internal static class AssetBundleBuilder
    {
        public static void Build(BuildTarget target, string platform)
        {
            var graph = new BuildGraph(platform, "AssetBundle");
            AddSteps(graph, target, graph.PreparePlatform(target));
            graph.Run();
        }

        public static BuildStep AddSteps(BuildGraph graph, BuildTarget target, BuildStep prepare)
        {
            AssetBundleBuild[] builds = null;
            var collect = graph.Add("收集 Asb 资源", step =>
            {
                step.inputs.Add("Assets/**/Asb/**");
                builds = new SingleBundleBuildStrategy().CollectBuilds();
                step.outputs.AddRange(builds.SelectMany(b => b.assetNames));
            }, prepare);

            return graph.Add("构建 AssetBundle", step =>
            {
                string output = graph.BundleDirectory;
                step.inputs.Add(target.ToString());
                step.inputs.AddRange(collect.outputs);
                Directory.CreateDirectory(output);
                var manifest = BuildPipeline.BuildAssetBundles(output, builds, BuildAssetBundleOptions.None, target);
                if (manifest == null)
                {
                    throw new BuildFailedException("AssetBundle build failed: " + output);
                }
                foreach (var name in manifest.GetAllAssetBundles().Append(graph.platform))
                {
                    var file = Path.Combine(output, name);
                    step.outputs.Add(file);
                    step.outputs.Add(file + ".manifest");
                }
            }, collect);
        }
    }
}
