using System.IO;
using System.Runtime.InteropServices;

namespace RelaxPhoto;

internal static partial class RecycleBin
{
    internal static unsafe bool MoveFile(string path, nint owner)
    {
        var attributes = File.GetAttributes(path);
        if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0 ||
            new DriveInfo(Path.GetPathRoot(path)!).DriveType is not DriveType.Fixed)
            return false;

        nint item = 0;
        nint operation = 0;
        try
        {
            var itemId = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"); // IShellItem
            Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(path, 0, &itemId, &item));
            var classId = new Guid("3ad05575-8857-4850-9277-11b85bdb8e09"); // FileOperation
            var operationId = new Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"); // IFileOperation
            Marshal.ThrowExceptionForHR(CoCreateInstance(&classId, 0, 1, &operationId, &operation));

            var slots = *(void***)operation;
            var setFlags = (delegate* unmanaged[Stdcall]<nint, uint, int>)slots[5];
            var setOwner = (delegate* unmanaged[Stdcall]<nint, nint, int>)slots[9];
            var delete = (delegate* unmanaged[Stdcall]<nint, nint, nint, int>)slots[18];
            var perform = (delegate* unmanaged[Stdcall]<nint, int>)slots[21];
            var getAborted = (delegate* unmanaged[Stdcall]<nint, int*, int>)slots[22];
            // RECYCLEONDELETE, ADDUNDORECORD, WANTNUKEWARNING, NO_CONNECTED_ELEMENTS, NOERRORUI.
            // Leave native confirmation available if Windows determines recycling is impossible.
            Marshal.ThrowExceptionForHR(setFlags(operation, 0x20086400));
            Marshal.ThrowExceptionForHR(setOwner(operation, owner));
            Marshal.ThrowExceptionForHR(delete(operation, item, 0));
            int result = perform(operation);
            int aborted = 0;
            Marshal.ThrowExceptionForHR(getAborted(operation, &aborted));
            Marshal.ThrowExceptionForHR(result);
            return aborted == 0 && !File.Exists(path);
        }
        finally
        {
            if (operation != 0)
                Marshal.Release(operation);
            if (item != 0)
                Marshal.Release(item);
        }
    }

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial int SHCreateItemFromParsingName(string path, nint binding, Guid* iid, nint* item);

    [LibraryImport("ole32.dll")]
    private static unsafe partial int CoCreateInstance(Guid* classId, nint outer, uint context, Guid* iid, nint* instance);
}
