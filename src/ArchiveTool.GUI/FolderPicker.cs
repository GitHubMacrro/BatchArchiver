using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace ArchiveTool.GUI
{
    public class FolderPicker
    {
        public string Title { get; set; } = "选择文件夹";
        public bool Multiselect { get; set; } = true;
        public string InitialDirectory { get; set; }

        public string[] SelectedPaths { get; private set; }

        public bool ShowDialog(System.Windows.Forms.IWin32Window owner)
        {
            var dialog = new FOSDialog();
            try
            {
                dialog.SetTitle(Title);
                dialog.SetOptions(Options(FOS.FOS_PICKFOLDERS, Multiselect));
                if (!string.IsNullOrEmpty(InitialDirectory))
                {
                    dialog.SetFolder(InitialDirectory);
                }

                int hr = dialog.Show(owner?.Handle ?? IntPtr.Zero);
                if (hr != 0) return false;

                SelectedPaths = dialog.GetResults();
                return true;
            }
            finally
            {
                Marshal.ReleaseComObject(dialog);
            }
        }

        private static uint Options(uint options, bool multiselect)
        {
            uint o = options;
            if (multiselect) o |= FOS.FOS_ALLOWMULTISELECT;
            o |= FOS.FOS_FORCEFILESYSTEM | FOS.FOS_NOCHANGEDIR;
            return o;
        }

        #region COM interop

        private static class FOS
        {
            public const uint FOS_PICKFOLDERS = 0x00000020;
            public const uint FOS_FORCEFILESYSTEM = 0x00000040;
            public const uint FOS_ALLOWMULTISELECT = 0x00000200;
            public const uint FOS_NOCHANGEDIR = 0x00000008;
        }

        [ComImport]
        [Guid("d57c7288-d4ad-4768-be02-9d969532d960")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOpenDialog
        {
            [PreserveSig]
            int Show(IntPtr parent);

            void SetFileTypes(uint cFileTypes, IntPtr rgFilterSpec);
            void SetFileTypeIndex(uint iFileType);
            void GetFileTypeIndex(out uint piFileType);
            void Advise(IntPtr pfde, out uint pdwCookie);
            void Unadvise(uint dwCookie);
            void SetOptions(uint fos);
            void GetOptions(out uint pfos);
            void SetDefaultFolder(IShellItem psi);
            void SetFolder(IShellItem psi);
            void GetFolder(out IShellItem ppsi);
            void GetCurrentSelection(out IShellItem ppsi);
            void SetFileName(string pszName);
            void GetFileName(out string pszName);
            void SetTitle(string pszTitle);
            void SetOkButtonLabel(string pszText);
            void SetFileNameLabel(string pszLabel);
            void GetResult(out IShellItem ppsi);
            void AddPlace(IShellItem psi, int fdop);
            void SetDefaultExtension(string pszDefaultExtension);
            void Close(int hr);
            void SetClientGuid(ref Guid guid);
            void ClearClientData();
            void SetFilter(IntPtr pFilter);
            void GetResults(out IShellItemArray ppenum);
            void GetSelectedItems(out IShellItemArray ppsai);
        }

        [ComImport]
        [Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
        private class FileOpenDialogRCW { }

        private class FOSDialog : IFileOpenDialog
        {
            private readonly IFileOpenDialog _dialog;

            public FOSDialog()
            {
                _dialog = (IFileOpenDialog)new FileOpenDialogRCW();
            }

            public void SetTitle(string title) => _dialog.SetTitle(title);

            public void SetOptions(uint options) => _dialog.SetOptions(options);

            public void SetFolder(string path)
            {
                var psi = CreateShellItem(path);
                _dialog.SetFolder(psi);
            }

            void IFileOpenDialog.SetFolder(IShellItem psi) => _dialog.SetFolder(psi);

            public string[] GetResults()
            {
                IShellItemArray items;
                _dialog.GetResults(out items);
                uint count;
                items.GetCount(out count);
                var result = new List<string>();
                for (uint i = 0; i < count; i++)
                {
                    IShellItem item;
                    items.GetItemAt(i, out item);
                    string name;
                    item.GetDisplayName(SIGDN.SIGDN_FILESYSPATH, out name);
                    if (!string.IsNullOrEmpty(name)) result.Add(name);
                }
                return result.ToArray();
            }

            public int Show(IntPtr parent) => _dialog.Show(parent);

            private static IShellItem CreateShellItem(string path)
            {
                Guid iid = typeof(IShellItem).GUID;
                IShellItem item;
                Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out item));
                return item;
            }

            public void SetFileTypes(uint c, IntPtr f) => _dialog.SetFileTypes(c, f);
            public void SetFileTypeIndex(uint i) => _dialog.SetFileTypeIndex(i);
            public void GetFileTypeIndex(out uint i) => _dialog.GetFileTypeIndex(out i);
            public void Advise(IntPtr p, out uint c) => _dialog.Advise(p, out c);
            public void Unadvise(uint c) => _dialog.Unadvise(c);
            public void GetOptions(out uint o) => _dialog.GetOptions(out o);
            public void SetDefaultFolder(IShellItem p) => _dialog.SetDefaultFolder(p);
            public void GetFolder(out IShellItem p) => _dialog.GetFolder(out p);
            public void GetCurrentSelection(out IShellItem p) => _dialog.GetCurrentSelection(out p);
            public void SetFileName(string n) => _dialog.SetFileName(n);
            public void GetFileName(out string n) => _dialog.GetFileName(out n);
            public void SetOkButtonLabel(string t) => _dialog.SetOkButtonLabel(t);
            public void SetFileNameLabel(string l) => _dialog.SetFileNameLabel(l);
            public void GetResult(out IShellItem p) => _dialog.GetResult(out p);
            public void AddPlace(IShellItem p, int f) => _dialog.AddPlace(p, f);
            public void SetDefaultExtension(string e) => _dialog.SetDefaultExtension(e);
            public void Close(int h) => _dialog.Close(h);
            public void SetClientGuid(ref Guid g) => _dialog.SetClientGuid(ref g);
            public void ClearClientData() => _dialog.ClearClientData();
            public void SetFilter(IntPtr f) => _dialog.SetFilter(f);
            public void GetResults(out IShellItemArray a) => _dialog.GetResults(out a);
            public void GetSelectedItems(out IShellItemArray a) => _dialog.GetSelectedItems(out a);
        }

        [ComImport]
        [Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler(IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid bhid, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem ppsi);
            void GetDisplayName(SIGDN sigdnName, out string ppszName);
            void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
            void Compare(IShellItem psi, uint hint, out int piOrder);
        }

        [ComImport]
        [Guid("b63ea76d-1f85-456f-a19c-48159efa858b")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItemArray
        {
            void BindToHandler(IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid bhid, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IntPtr ppv);
            void GetPropertyStore(int flags, ref Guid riid, out IntPtr ppv);
            void GetPropertyDescriptionList(ref IntPtr keyType, ref Guid riid, out IntPtr ppv);
            void GetAttributes(uint attFlags, uint sfgaoMask, out uint psfgaoAttribs);
            void GetCount(out uint pdwNumItems);
            void GetItemAt(uint dwIndex, out IShellItem ppsi);
            void EnumItems(out IntPtr ppenum);
        }

        private enum SIGDN : uint
        {
            SIGDN_FILESYSPATH = 0x80058000,
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHCreateItemFromParsingName(
            [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
            IntPtr pbc,
            ref Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItem ppv);

        #endregion
    }
}
