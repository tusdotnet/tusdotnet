using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

// General Information about an assembly is controlled through the following
// set of attributes. Change these attribute values to modify the information
// associated with an assembly.
[assembly: AssemblyTitle("tusdotnet")]
[assembly: AssemblyDescription(
    ".NET server implementation of the Tus protocol for resumable file uploads. Read more at https://github.com/tusdotnet/tusdotnet and http://tus.io"
)]
[assembly: AssemblyConfiguration("")]
[assembly: AssemblyCompany("Stefan Matsson")]
[assembly: AssemblyProduct("tusdotnet")]
[assembly: AssemblyCopyright("Copyright © Stefan Matsson 2016")]
[assembly: AssemblyTrademark("")]
[assembly: AssemblyCulture("")]

// Setting ComVisible to false makes the types in this assembly not visible
// to COM components.  If you need to access a type in this assembly from
// COM, set the ComVisible attribute to true on that type.
[assembly: ComVisible(false)]

// The following GUID is for the ID of the typelib if this project is exposed to COM
[assembly: Guid("b4e9d703-08db-4c5c-aa99-01517e066393")]

// Version information for an assembly consists of the following four values:
//
//      Major Version
//      Minor Version
//      Build Number
//      Revision
//
// You can specify all the values or you can default the Build and Revision Numbers
// by using the '*' as shown below:
// [assembly: AssemblyVersion("1.0.*")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0.0.0")]
[assembly: InternalsVisibleTo("tusdotnet.benchmark")]
[assembly: InternalsVisibleTo("tusdotnet.integrationtests")]
[assembly: InternalsVisibleTo("tusdotnet.tests.usetus")]
[assembly: InternalsVisibleTo("tusdotnet.tests.maptus")]
[assembly: InternalsVisibleTo("tusdotnet.tests.protocolhandler.controller")]
[assembly: InternalsVisibleTo("tusdotnet.tests.protocolhandler.minimalapi")]
