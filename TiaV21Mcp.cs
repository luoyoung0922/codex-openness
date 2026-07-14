using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;

namespace TiaV21Mcp
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                Bootstrap.Initialize();
                Console.InputEncoding = new UTF8Encoding(false);
                Console.OutputEncoding = new UTF8Encoding(false);
                new McpServer().Run();
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("TiaV21Mcp fatal error: " + ex);
                return 1;
            }
        }
    }

    internal static class Bootstrap
    {
        internal static readonly string PortalRoot =
            Environment.GetEnvironmentVariable("TIA_PORTAL_ROOT") ?? @"F:\TIA21\Portal V21";

        internal static readonly string ApiDirectory = Path.Combine(PortalRoot, @"PublicAPI\V21\net48");

        internal static void Initialize()
        {
            AppDomain.CurrentDomain.AssemblyResolve += ResolveAssembly;
            Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
        }

        private static Assembly ResolveAssembly(object sender, ResolveEventArgs args)
        {
            string fileName = new AssemblyName(args.Name).Name + ".dll";
            string[] directories = new string[]
            {
                ApiDirectory,
                Path.Combine(PortalRoot, @"Bin\PublicAPI"),
                Path.Combine(PortalRoot, "Bin")
            };

            foreach (string directory in directories)
            {
                string candidate = Path.Combine(directory, fileName);
                if (File.Exists(candidate))
                    return Assembly.LoadFrom(candidate);
            }

            return null;
        }
    }

    internal sealed partial class McpServer : IDisposable
    {
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();
        private TiaPortal _portal;
        private int? _attachedProcessId;

        internal void Run()
        {
            Log("Started. TIA root: " + Bootstrap.PortalRoot);
            string line;
            while ((line = Console.In.ReadLine()) != null)
            {
                if (String.IsNullOrWhiteSpace(line))
                    continue;

                object response = HandleLine(line);
                if (response != null)
                {
                    Console.Out.WriteLine(ToAsciiJson(_json.Serialize(response)));
                    Console.Out.Flush();
                }
            }

            Dispose();
        }

        private object HandleLine(string line)
        {
            object id = null;
            try
            {
                // Some Windows shells prepend a BOM to the first piped line.
                int jsonStart = line.IndexOf('{');
                if (jsonStart > 0)
                    line = line.Substring(jsonStart);
                Dictionary<string, object> request = _json.DeserializeObject(line) as Dictionary<string, object>;
                if (request == null)
                    throw new InvalidOperationException("Request must be a JSON object.");

                request.TryGetValue("id", out id);
                string method = GetString(request, "method", true);
                Dictionary<string, object> parameters = GetDictionary(request, "params");

                if (method == "notifications/initialized" || method == "notifications/cancelled")
                    return null;
                if (method == "initialize")
                    return Success(id, InitializeResult(parameters));
                if (method == "ping")
                    return Success(id, new Dictionary<string, object>());
                if (method == "tools/list")
                    return Success(id, ToolsList());
                if (method == "tools/call")
                    return Success(id, CallTool(parameters));

                return RpcError(id, -32601, "Method not found: " + method);
            }
            catch (Exception ex)
            {
                Log(ex.ToString());
                return RpcError(id, -32603, FriendlyException(ex));
            }
        }

        private object InitializeResult(Dictionary<string, object> parameters)
        {
            string protocolVersion = GetString(parameters, "protocolVersion", false);
            if (String.IsNullOrEmpty(protocolVersion))
                protocolVersion = "2025-06-18";

            return new Dictionary<string, object>
            {
                { "protocolVersion", protocolVersion },
                { "capabilities", new Dictionary<string, object>
                    {
                        { "tools", new Dictionary<string, object> { { "listChanged", false } } }
                    }
                },
                { "serverInfo", new Dictionary<string, object>
                    {
                        { "name", "tia-v21-openness" },
                        { "version", "1.0.0" }
                    }
                },
                { "instructions", "TIA Portal V21 offline engineering tools. Attach first. Mutating operations require confirm=true; online download and CPU control are intentionally unavailable." }
            };
        }

        private object ToolsList()
        {
            object noArgs = Schema(new Dictionary<string, object>());
            object fullArgs = ExtendedArgumentsSchema();
            var processIdProperties = new Dictionary<string, object>
            {
                { "processId", new Dictionary<string, object>
                    {
                        { "type", "integer" },
                        { "description", "TIA Portal process ID. Omit when exactly one process is running." }
                    }
                }
            };

            return new Dictionary<string, object>
            {
                { "tools", new object[]
                    {
                        Tool("tia_status", "Show API paths, detected TIA Portal processes, and current attachment state.", noArgs),
                        Tool("tia_attach", "Attach this MCP server to an already running TIA Portal V21 process. TIA may show an Openness access confirmation dialog.", Schema(processIdProperties)),
                        Tool("tia_detach", "Detach from TIA Portal without closing TIA Portal.", noArgs),
                        Tool("tia_list_projects", "List projects currently open in the attached TIA Portal process.", noArgs),
                        Tool("tia_list_devices", "List top-level hardware devices in all open projects.", noArgs),
                        Tool("tia_list_plc_software", "Find PLC software containers recursively in all hardware devices.", noArgs),
                        Tool("tia_list_blocks", "List PLC blocks recursively, including language and consistency state.", noArgs),
                        Tool("tia_open_project", "Open an existing .ap21 project. Requires projectPath and confirm=true.", fullArgs),
                        Tool("tia_create_project", "Create a V21 project. Requires directoryPath, newProjectName and confirm=true.", fullArgs),
                        Tool("tia_save_project", "Save a project. Requires projectName and confirm=true.", fullArgs),
                        Tool("tia_close_project", "Close a project without saving. Requires projectName and confirm=true.", fullArgs),
                        Tool("tia_compile_plc", "Compile PLC software and return hierarchical diagnostics. Requires softwareName and confirm=true.", fullArgs),
                        Tool("tia_export_block", "Export one PLC block as SimaticML XML. Requires softwareName, blockName and filePath.", fullArgs),
                        Tool("tia_import_block", "Import/overwrite a block XML. Requires softwareName, filePath and confirm=true.", fullArgs),
                        Tool("tia_delete_block", "Delete a PLC block. Requires softwareName, blockName and confirmName equal to blockName.", fullArgs),
                        Tool("tia_list_external_sources", "List PLC external source objects.", noArgs),
                        Tool("tia_import_external_source", "Create an external source from a file. Requires softwareName, sourceName, filePath and confirm=true.", fullArgs),
                        Tool("tia_generate_blocks_from_source", "Generate blocks from an external source. Requires softwareName, sourceName and confirm=true.", fullArgs),
                        Tool("tia_list_tag_tables", "List PLC tag tables and their tags.", noArgs),
                        Tool("tia_export_tag_table", "Export a tag table as SimaticML XML. Requires softwareName, tagTableName and filePath.", fullArgs),
                        Tool("tia_import_tag_table", "Import/overwrite a tag table XML. Requires softwareName, filePath and confirm=true.", fullArgs)
                    }
                }
            };
        }

        private object CallTool(Dictionary<string, object> parameters)
        {
            string name = GetString(parameters, "name", true);
            Dictionary<string, object> arguments = GetDictionary(parameters, "arguments");

            try
            {
                object value;
                switch (name)
                {
                    case "tia_status": value = GetStatus(); break;
                    case "tia_attach": value = Attach(arguments); break;
                    case "tia_detach": value = Detach(); break;
                    case "tia_list_projects": value = ListProjects(); break;
                    case "tia_list_devices": value = ListDevices(); break;
                    case "tia_list_plc_software": value = ListPlcSoftware(false); break;
                    case "tia_list_blocks": value = ListPlcSoftware(true); break;
                    case "tia_open_project": value = OpenProject(arguments); break;
                    case "tia_create_project": value = CreateProject(arguments); break;
                    case "tia_save_project": value = SaveProject(arguments); break;
                    case "tia_close_project": value = CloseProject(arguments); break;
                    case "tia_compile_plc": value = CompilePlc(arguments); break;
                    case "tia_export_block": value = ExportBlock(arguments); break;
                    case "tia_import_block": value = ImportBlock(arguments); break;
                    case "tia_delete_block": value = DeleteBlock(arguments); break;
                    case "tia_list_external_sources": value = ListExternalSources(); break;
                    case "tia_import_external_source": value = ImportExternalSource(arguments); break;
                    case "tia_generate_blocks_from_source": value = GenerateBlocksFromSource(arguments); break;
                    case "tia_list_tag_tables": value = ListTagTables(); break;
                    case "tia_export_tag_table": value = ExportTagTable(arguments); break;
                    case "tia_import_tag_table": value = ImportTagTable(arguments); break;
                    default: return ToolError("Unknown tool: " + name);
                }

                return ToolResult(value);
            }
            catch (Exception ex)
            {
                Log("Tool " + name + " failed: " + ex);
                return ToolError(FriendlyException(ex));
            }
        }

        private object GetStatus()
        {
            var processes = new List<object>();
            foreach (TiaPortalProcess process in TiaPortal.GetProcesses())
            {
                processes.Add(new Dictionary<string, object>
                {
                    { "id", process.Id },
                    { "path", Convert.ToString(process.Path) },
                    { "mode", process.Mode.ToString() },
                    { "acquisitionTime", process.AcquisitionTime.ToString("o") }
                });
            }

            return new Dictionary<string, object>
            {
                { "portalRoot", Bootstrap.PortalRoot },
                { "apiDirectory", Bootstrap.ApiDirectory },
                { "apiAvailable", File.Exists(Path.Combine(Bootstrap.ApiDirectory, "Siemens.Engineering.Base.dll")) },
                { "attached", _portal != null },
                { "attachedProcessId", _attachedProcessId.HasValue ? (object)_attachedProcessId.Value : null },
                { "processes", processes.ToArray() }
            };
        }

        private object Attach(Dictionary<string, object> arguments)
        {
            IList<TiaPortalProcess> processes = TiaPortal.GetProcesses();
            if (processes.Count == 0)
                throw new InvalidOperationException("No running TIA Portal process was found. Start TIA Portal V21 first.");

            int requestedId = GetInt(arguments, "processId", -1);
            TiaPortalProcess selected = null;
            foreach (TiaPortalProcess process in processes)
            {
                if (requestedId < 0 || process.Id == requestedId)
                {
                    if (selected != null && requestedId < 0)
                        throw new InvalidOperationException("Multiple TIA Portal processes are running. Call tia_attach with processId.");
                    selected = process;
                }
            }

            if (selected == null)
                throw new InvalidOperationException("TIA Portal process not found: " + requestedId);

            DetachInternal();
            _portal = selected.Attach();
            _attachedProcessId = selected.Id;
            return new Dictionary<string, object>
            {
                { "attached", true },
                { "processId", selected.Id },
                { "path", Convert.ToString(selected.Path) },
                { "note", "If TIA displayed an Openness prompt, keep access allowed for this executable." }
            };
        }

        private object Detach()
        {
            bool wasAttached = _portal != null;
            DetachInternal();
            return new Dictionary<string, object> { { "detached", wasAttached } };
        }

        private object ListProjects()
        {
            EnsureAttached();
            var projects = new List<object>();
            foreach (Project project in _portal.Projects)
            {
                projects.Add(new Dictionary<string, object>
                {
                    { "name", project.Name },
                    { "path", project.Path == null ? null : project.Path.FullName },
                    { "isPrimary", project.IsPrimary }
                });
            }
            return new Dictionary<string, object> { { "projects", projects.ToArray() } };
        }

        private object ListDevices()
        {
            EnsureAttached();
            var devices = new List<object>();
            foreach (Project project in _portal.Projects)
            {
                foreach (Device device in project.Devices)
                {
                    devices.Add(new Dictionary<string, object>
                    {
                        { "project", project.Name },
                        { "name", device.Name },
                        { "typeIdentifier", Convert.ToString(SafeAttribute(device, "TypeIdentifier")) },
                        { "deviceItems", device.DeviceItems.Count }
                    });
                }
            }
            return new Dictionary<string, object> { { "devices", devices.ToArray() } };
        }

        private object ListPlcSoftware(bool includeBlocks)
        {
            EnsureAttached();
            var softwareEntries = new List<object>();
            foreach (Project project in _portal.Projects)
            {
                foreach (Device device in project.Devices)
                {
                    foreach (DeviceItem item in device.DeviceItems)
                        CollectPlcSoftware(project.Name, device.Name, item, includeBlocks, softwareEntries);
                }
            }

            return new Dictionary<string, object>
            {
                { includeBlocks ? "plcPrograms" : "plcSoftware", softwareEntries.ToArray() }
            };
        }

        private void CollectPlcSoftware(string projectName, string deviceName, DeviceItem item, bool includeBlocks, List<object> output)
        {
            SoftwareContainer container = item.GetService<SoftwareContainer>();
            PlcSoftware plc = container == null ? null : container.Software as PlcSoftware;
            if (plc != null)
            {
                var entry = new Dictionary<string, object>
                {
                    { "project", projectName },
                    { "device", deviceName },
                    { "deviceItem", item.Name },
                    { "software", plc.Name }
                };

                if (includeBlocks)
                {
                    var blocks = new List<object>();
                    CollectBlocks(plc.BlockGroup, "", blocks);
                    entry.Add("blocks", blocks.ToArray());
                }

                output.Add(entry);
            }

            foreach (DeviceItem child in item.DeviceItems)
                CollectPlcSoftware(projectName, deviceName, child, includeBlocks, output);
        }

        private static void CollectBlocks(PlcBlockGroup group, string parentPath, List<object> output)
        {
            string groupPath = String.IsNullOrEmpty(parentPath) ? group.Name : parentPath + "/" + group.Name;
            foreach (PlcBlock block in group.Blocks)
            {
                output.Add(new Dictionary<string, object>
                {
                    { "group", groupPath },
                    { "name", block.Name },
                    { "number", block.Number },
                    { "language", block.ProgrammingLanguage.ToString() },
                    { "isConsistent", block.IsConsistent },
                    { "modified", block.ModifiedDate.ToString("o") }
                });
            }

            foreach (PlcBlockGroup child in group.Groups)
                CollectBlocks(child, groupPath, output);
        }

        private static object SafeAttribute(IEngineeringObject engineeringObject, string name)
        {
            try { return engineeringObject.GetAttribute(name); }
            catch { return null; }
        }

        private void EnsureAttached()
        {
            if (_portal == null)
                throw new InvalidOperationException("Not attached. Call tia_status, then tia_attach first.");
        }

        private void DetachInternal()
        {
            if (_portal != null)
            {
                _portal.Dispose();
                _portal = null;
                _attachedProcessId = null;
            }
        }

        public void Dispose()
        {
            DetachInternal();
        }

        private object ToolResult(object value)
        {
            return new Dictionary<string, object>
            {
                { "content", new object[]
                    {
                        new Dictionary<string, object>
                        {
                            { "type", "text" },
                            { "text", _json.Serialize(value) }
                        }
                    }
                }
            };
        }

        private static object ToolError(string message)
        {
            return new Dictionary<string, object>
            {
                { "isError", true },
                { "content", new object[]
                    {
                        new Dictionary<string, object>
                        {
                            { "type", "text" },
                            { "text", message }
                        }
                    }
                }
            };
        }

        private static object Tool(string name, string description, object inputSchema)
        {
            return new Dictionary<string, object>
            {
                { "name", name },
                { "description", description },
                { "inputSchema", inputSchema }
            };
        }

        private static object Schema(Dictionary<string, object> properties)
        {
            return new Dictionary<string, object>
            {
                { "type", "object" },
                { "properties", properties },
                { "additionalProperties", false }
            };
        }

        private static Dictionary<string, object> Success(object id, object result)
        {
            return new Dictionary<string, object>
            {
                { "jsonrpc", "2.0" },
                { "id", id },
                { "result", result }
            };
        }

        private static Dictionary<string, object> RpcError(object id, int code, string message)
        {
            return new Dictionary<string, object>
            {
                { "jsonrpc", "2.0" },
                { "id", id },
                { "error", new Dictionary<string, object>
                    {
                        { "code", code },
                        { "message", message }
                    }
                }
            };
        }

        private static Dictionary<string, object> GetDictionary(Dictionary<string, object> source, string key)
        {
            object value;
            if (source != null && source.TryGetValue(key, out value))
            {
                var dictionary = value as Dictionary<string, object>;
                if (dictionary != null)
                    return dictionary;
            }
            return new Dictionary<string, object>();
        }

        private static string GetString(Dictionary<string, object> source, string key, bool required)
        {
            object value;
            if (source != null && source.TryGetValue(key, out value) && value != null)
                return Convert.ToString(value);
            if (required)
                throw new InvalidOperationException("Missing string field: " + key);
            return null;
        }

        private static int GetInt(Dictionary<string, object> source, string key, int defaultValue)
        {
            object value;
            if (source != null && source.TryGetValue(key, out value) && value != null)
                return Convert.ToInt32(value);
            return defaultValue;
        }

        private static string FriendlyException(Exception exception)
        {
            Exception current = exception;
            while (current.InnerException != null)
                current = current.InnerException;
            return current.GetType().Name + ": " + current.Message;
        }

        private static void Log(string message)
        {
            Console.Error.WriteLine("[tia-v21-mcp] " + message);
        }

        private static string ToAsciiJson(string value)
        {
            StringBuilder output = new StringBuilder(value.Length);
            foreach (char c in value)
            {
                if (c > 127)
                    output.Append("\\u").Append(((int)c).ToString("x4"));
                else
                    output.Append(c);
            }
            return output.ToString();
        }
    }
}
