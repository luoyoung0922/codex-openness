using System;
using System.Collections.Generic;
using System.IO;
using Siemens.Engineering;
using Siemens.Engineering.Compiler;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using Siemens.Engineering.SW.ExternalSources;
using Siemens.Engineering.SW.Tags;

namespace TiaV21Mcp
{
    internal sealed partial class McpServer
    {
        private sealed class PlcContext
        {
            internal Project Project;
            internal Device Device;
            internal DeviceItem Item;
            internal PlcSoftware Software;
        }

        private static object ExtendedArgumentsSchema()
        {
            var properties = new Dictionary<string, object>();
            string[] strings = new string[]
            {
                "projectName", "projectPath", "directoryPath", "newProjectName",
                "softwareName", "blockName", "sourceName", "tagTableName",
                "filePath", "confirmName"
            };
            foreach (string name in strings)
                properties.Add(name, new Dictionary<string, object> { { "type", "string" } });
            properties.Add("confirm", new Dictionary<string, object>
            {
                { "type", "boolean" },
                { "description", "Must be true for operations that modify a TIA project." }
            });
            return Schema(properties);
        }

        private object OpenProject(Dictionary<string, object> arguments)
        {
            EnsureAttached();
            RequireConfirmation(arguments);
            string path = RequireString(arguments, "projectPath");
            FileInfo file = new FileInfo(path);
            if (!file.Exists)
                throw new FileNotFoundException("Project file not found.", path);
            Project project = _portal.Projects.Open(file);
            return ProjectInfo(project);
        }

        private object CreateProject(Dictionary<string, object> arguments)
        {
            EnsureAttached();
            RequireConfirmation(arguments);
            string directoryPath = RequireString(arguments, "directoryPath");
            string name = RequireString(arguments, "newProjectName");
            DirectoryInfo directory = new DirectoryInfo(directoryPath);
            if (!directory.Exists)
                directory.Create();
            Project project = _portal.Projects.Create(directory, name);
            return ProjectInfo(project);
        }

        private object SaveProject(Dictionary<string, object> arguments)
        {
            RequireConfirmation(arguments);
            Project project = FindProject(RequireString(arguments, "projectName"));
            project.Save();
            return new Dictionary<string, object> { { "saved", true }, { "project", project.Name } };
        }

        private object CloseProject(Dictionary<string, object> arguments)
        {
            RequireConfirmation(arguments);
            Project project = FindProject(RequireString(arguments, "projectName"));
            string name = project.Name;
            project.Close();
            return new Dictionary<string, object>
            {
                { "closed", true }, { "project", name },
                { "note", "Close does not automatically save; call tia_save_project first when needed." }
            };
        }

        private object CompilePlc(Dictionary<string, object> arguments)
        {
            RequireConfirmation(arguments);
            PlcContext context = FindSoftware(arguments);
            ICompilable compilable = context.Software.GetService<ICompilable>();
            if (compilable == null)
                throw new InvalidOperationException("PLC software does not expose the compilation service.");
            CompilerResult result = compilable.Compile();
            var messages = new List<object>();
            foreach (CompilerResultMessage message in result.Messages)
                AddCompilerMessage(message, messages);
            return new Dictionary<string, object>
            {
                { "project", context.Project.Name },
                { "software", context.Software.Name },
                { "state", result.State.ToString() },
                { "errors", result.ErrorCount },
                { "warnings", result.WarningCount },
                { "messages", messages.ToArray() }
            };
        }

        private static void AddCompilerMessage(CompilerResultMessage message, List<object> output)
        {
            output.Add(new Dictionary<string, object>
            {
                { "state", message.State.ToString() },
                { "description", message.Description },
                { "path", Convert.ToString(message.Path) },
                { "errors", message.ErrorCount },
                { "warnings", message.WarningCount }
            });
            foreach (CompilerResultMessage child in message.Messages)
                AddCompilerMessage(child, output);
        }

        private object ExportBlock(Dictionary<string, object> arguments)
        {
            PlcContext context = FindSoftware(arguments);
            string blockName = RequireString(arguments, "blockName");
            PlcBlock block = FindBlock(context.Software.BlockGroup, blockName);
            if (block == null)
                throw new InvalidOperationException("Block not found: " + blockName);
            FileInfo file = PrepareOutputFile(RequireString(arguments, "filePath"));
            block.Export(file, ExportOptions.WithDefaults);
            return new Dictionary<string, object>
            {
                { "exported", true }, { "software", context.Software.Name },
                { "block", block.Name }, { "filePath", file.FullName }
            };
        }

        private object ImportBlock(Dictionary<string, object> arguments)
        {
            RequireConfirmation(arguments);
            PlcContext context = FindSoftware(arguments);
            FileInfo file = RequireInputFile(arguments);
            IList<PlcBlock> blocks = context.Software.BlockGroup.Blocks.Import(file, ImportOptions.Override);
            var names = new List<string>();
            foreach (PlcBlock block in blocks) names.Add(block.Name);
            return new Dictionary<string, object>
            {
                { "imported", true }, { "software", context.Software.Name },
                { "blocks", names.ToArray() }, { "filePath", file.FullName }
            };
        }

        private object DeleteBlock(Dictionary<string, object> arguments)
        {
            PlcContext context = FindSoftware(arguments);
            string blockName = RequireString(arguments, "blockName");
            string confirmName = RequireString(arguments, "confirmName");
            if (!String.Equals(blockName, confirmName, StringComparison.Ordinal))
                throw new InvalidOperationException("confirmName must exactly equal blockName.");
            PlcBlock block = FindBlock(context.Software.BlockGroup, blockName);
            if (block == null)
                throw new InvalidOperationException("Block not found: " + blockName);
            block.Delete();
            return new Dictionary<string, object> { { "deleted", true }, { "block", blockName } };
        }

        private object ListExternalSources()
        {
            EnsureAttached();
            var entries = new List<object>();
            foreach (PlcContext context in GetAllSoftware())
                CollectSources(context, context.Software.ExternalSourceGroup, "", entries);
            return new Dictionary<string, object> { { "externalSources", entries.ToArray() } };
        }

        private static void CollectSources(PlcContext context, PlcExternalSourceGroup group, string parent, List<object> output)
        {
            string path = String.IsNullOrEmpty(parent) ? group.Name : parent + "/" + group.Name;
            foreach (PlcExternalSource source in group.ExternalSources)
            {
                output.Add(new Dictionary<string, object>
                {
                    { "project", context.Project.Name }, { "software", context.Software.Name },
                    { "group", path }, { "name", source.Name }
                });
            }
            foreach (PlcExternalSourceGroup child in group.Groups)
                CollectSources(context, child, path, output);
        }

        private object ImportExternalSource(Dictionary<string, object> arguments)
        {
            RequireConfirmation(arguments);
            PlcContext context = FindSoftware(arguments);
            string name = RequireString(arguments, "sourceName");
            FileInfo file = RequireInputFile(arguments);
            PlcExternalSource source = context.Software.ExternalSourceGroup.ExternalSources.CreateFromFile(name, file.FullName);
            return new Dictionary<string, object>
            {
                { "created", true }, { "software", context.Software.Name },
                { "source", source.Name }, { "filePath", file.FullName }
            };
        }

        private object GenerateBlocksFromSource(Dictionary<string, object> arguments)
        {
            RequireConfirmation(arguments);
            PlcContext context = FindSoftware(arguments);
            string name = RequireString(arguments, "sourceName");
            PlcExternalSource source = FindSource(context.Software.ExternalSourceGroup, name);
            if (source == null)
                throw new InvalidOperationException("External source not found: " + name);
            IList<IEngineeringObject> generated = source.GenerateBlocksFromSource(GenerateBlockOption.None);
            var generatedNames = new List<string>();
            foreach (IEngineeringObject item in generated)
                generatedNames.Add(Convert.ToString(SafeAttribute(item, "Name")));
            return new Dictionary<string, object>
            {
                { "generated", true }, { "source", source.Name }, { "items", generatedNames.ToArray() }
            };
        }

        private object ListTagTables()
        {
            EnsureAttached();
            var entries = new List<object>();
            foreach (PlcContext context in GetAllSoftware())
                CollectTagTables(context, context.Software.TagTableGroup, "", entries);
            return new Dictionary<string, object> { { "tagTables", entries.ToArray() } };
        }

        private static void CollectTagTables(PlcContext context, PlcTagTableGroup group, string parent, List<object> output)
        {
            string path = String.IsNullOrEmpty(parent) ? group.Name : parent + "/" + group.Name;
            foreach (PlcTagTable table in group.TagTables)
            {
                var tags = new List<object>();
                foreach (PlcTag tag in table.Tags)
                {
                    tags.Add(new Dictionary<string, object>
                    {
                        { "name", tag.Name }, { "dataType", tag.DataTypeName },
                        { "address", tag.LogicalAddress }, { "externalAccessible", tag.ExternalAccessible },
                        { "externalWritable", tag.ExternalWritable }, { "externalVisible", tag.ExternalVisible }
                    });
                }
                output.Add(new Dictionary<string, object>
                {
                    { "project", context.Project.Name }, { "software", context.Software.Name },
                    { "group", path }, { "name", table.Name }, { "isDefault", table.IsDefault },
                    { "tags", tags.ToArray() }
                });
            }
            foreach (PlcTagTableGroup child in group.Groups)
                CollectTagTables(context, child, path, output);
        }

        private object ExportTagTable(Dictionary<string, object> arguments)
        {
            PlcContext context = FindSoftware(arguments);
            string name = RequireString(arguments, "tagTableName");
            PlcTagTable table = FindTagTable(context.Software.TagTableGroup, name);
            if (table == null)
                throw new InvalidOperationException("Tag table not found: " + name);
            FileInfo file = PrepareOutputFile(RequireString(arguments, "filePath"));
            table.Export(file, ExportOptions.WithDefaults);
            return new Dictionary<string, object> { { "exported", true }, { "tagTable", name }, { "filePath", file.FullName } };
        }

        private object ImportTagTable(Dictionary<string, object> arguments)
        {
            RequireConfirmation(arguments);
            PlcContext context = FindSoftware(arguments);
            FileInfo file = RequireInputFile(arguments);
            IList<PlcTagTable> tables = context.Software.TagTableGroup.TagTables.Import(file, ImportOptions.Override);
            var names = new List<string>();
            foreach (PlcTagTable table in tables) names.Add(table.Name);
            return new Dictionary<string, object> { { "imported", true }, { "tagTables", names.ToArray() }, { "filePath", file.FullName } };
        }

        private Project FindProject(string name)
        {
            EnsureAttached();
            Project match = null;
            foreach (Project project in _portal.Projects)
            {
                if (String.Equals(project.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    if (match != null) throw new InvalidOperationException("Project name is ambiguous: " + name);
                    match = project;
                }
            }
            if (match == null) throw new InvalidOperationException("Project not found: " + name);
            return match;
        }

        private PlcContext FindSoftware(Dictionary<string, object> arguments)
        {
            EnsureAttached();
            string name = RequireString(arguments, "softwareName");
            string projectName = GetString(arguments, "projectName", false);
            PlcContext match = null;
            foreach (PlcContext context in GetAllSoftware())
            {
                if (String.Equals(context.Software.Name, name, StringComparison.OrdinalIgnoreCase) &&
                    (String.IsNullOrEmpty(projectName) || String.Equals(context.Project.Name, projectName, StringComparison.OrdinalIgnoreCase)))
                {
                    if (match != null) throw new InvalidOperationException("PLC software name is ambiguous; also pass projectName.");
                    match = context;
                }
            }
            if (match == null) throw new InvalidOperationException("PLC software not found: " + name);
            return match;
        }

        private IEnumerable<PlcContext> GetAllSoftware()
        {
            foreach (Project project in _portal.Projects)
                foreach (Device device in project.Devices)
                    foreach (DeviceItem item in device.DeviceItems)
                        foreach (PlcContext context in GetSoftwareRecursive(project, device, item))
                            yield return context;
        }

        private static IEnumerable<PlcContext> GetSoftwareRecursive(Project project, Device device, DeviceItem item)
        {
            SoftwareContainer container = item.GetService<SoftwareContainer>();
            PlcSoftware software = container == null ? null : container.Software as PlcSoftware;
            if (software != null)
                yield return new PlcContext { Project = project, Device = device, Item = item, Software = software };
            foreach (DeviceItem child in item.DeviceItems)
                foreach (PlcContext context in GetSoftwareRecursive(project, device, child))
                    yield return context;
        }

        private static PlcBlock FindBlock(PlcBlockGroup group, string name)
        {
            foreach (PlcBlock block in group.Blocks)
                if (String.Equals(block.Name, name, StringComparison.OrdinalIgnoreCase)) return block;
            foreach (PlcBlockGroup child in group.Groups)
            {
                PlcBlock found = FindBlock(child, name);
                if (found != null) return found;
            }
            return null;
        }

        private static PlcExternalSource FindSource(PlcExternalSourceGroup group, string name)
        {
            foreach (PlcExternalSource source in group.ExternalSources)
                if (String.Equals(source.Name, name, StringComparison.OrdinalIgnoreCase)) return source;
            foreach (PlcExternalSourceGroup child in group.Groups)
            {
                PlcExternalSource found = FindSource(child, name);
                if (found != null) return found;
            }
            return null;
        }

        private static PlcTagTable FindTagTable(PlcTagTableGroup group, string name)
        {
            foreach (PlcTagTable table in group.TagTables)
                if (String.Equals(table.Name, name, StringComparison.OrdinalIgnoreCase)) return table;
            foreach (PlcTagTableGroup child in group.Groups)
            {
                PlcTagTable found = FindTagTable(child, name);
                if (found != null) return found;
            }
            return null;
        }

        private static object ProjectInfo(Project project)
        {
            return new Dictionary<string, object>
            {
                { "name", project.Name },
                { "path", project.Path == null ? null : project.Path.FullName },
                { "isPrimary", project.IsPrimary }
            };
        }

        private static void RequireConfirmation(Dictionary<string, object> arguments)
        {
            object value;
            if (!arguments.TryGetValue("confirm", out value) || value == null || !Convert.ToBoolean(value))
                throw new InvalidOperationException("This operation modifies the TIA project. Pass confirm=true explicitly.");
        }

        private static string RequireString(Dictionary<string, object> arguments, string name)
        {
            string value = GetString(arguments, name, true);
            if (String.IsNullOrWhiteSpace(value)) throw new InvalidOperationException(name + " cannot be empty.");
            return value;
        }

        private static FileInfo RequireInputFile(Dictionary<string, object> arguments)
        {
            string path = RequireString(arguments, "filePath");
            FileInfo file = new FileInfo(path);
            if (!file.Exists) throw new FileNotFoundException("Input file not found.", path);
            return file;
        }

        private static FileInfo PrepareOutputFile(string path)
        {
            FileInfo file = new FileInfo(path);
            if (file.Directory != null && !file.Directory.Exists) file.Directory.Create();
            return file;
        }
    }
}
