using System.Diagnostics;
using System.Runtime.InteropServices;
using WinLevers.Core.Startup;

namespace WinLevers.Windows.Startup;

/// <summary>A file's signature, signer, version information and creation time.</summary>
/// <remarks>
/// The signature is checked with WinVerifyTrust, the check Explorer's
/// Properties dialog makes, against the file's own embedded signature or,
/// for most of Windows' own files, the system catalog that lists its hash.
/// Revocation is not checked: that would go to the network, and WinLevers
/// makes no network requests.
/// </remarks>
public sealed partial class WindowsFileInspector : IFileInspector
{
    private const int TrustENoSignature = unchecked((int)0x800B0100);

    /// <inheritdoc/>
    public FileFacts Inspect(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return FileFacts.MissingFile(path);
            }

            string? company = null, description = null;

            try
            {
                var version = FileVersionInfo.GetVersionInfo(path);
                company = Blank(version.CompanyName);
                description = Blank(version.FileDescription);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Version information is a nicety; the signature is the point.
            }

            var (result, signer) = VerifyEmbedded(path);

            if (result == TrustENoSignature)
            {
                (result, signer) = VerifyCatalog(path);
            }

            var state = result switch
            {
                0 => SignatureState.Verified,
                TrustENoSignature => SignatureState.Unsigned,
                _ => SignatureState.Invalid,
            };

            return new FileFacts(path, state, signer, company, description, File.GetCreationTimeUtc(path));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new FileFacts(path, SignatureState.Unknown, null, null, null, null);
        }
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static (int Result, string? Signer) VerifyEmbedded(string path)
    {
        var pathPointer = Marshal.StringToHGlobalUni(path);
        var info = Marshal.AllocHGlobal(Marshal.SizeOf<WintrustFileInfo>());

        try
        {
            Marshal.StructureToPtr(new WintrustFileInfo
            {
                Size = (uint)Marshal.SizeOf<WintrustFileInfo>(),
                FilePath = pathPointer,
            }, info, false);

            return Verify(ChoiceFile, info);
        }
        finally
        {
            Marshal.FreeHGlobal(info);
            Marshal.FreeHGlobal(pathPointer);
        }
    }

    // Most of Windows' own files carry no signature of their own: their hash
    // is listed in a signed catalog instead. Newer catalogs use SHA-256 and
    // older ones SHA-1, so both are looked in.
    private static unsafe (int Result, string? Signer) VerifyCatalog(string path)
    {
        // Big enough for any hash a catalog uses (SHA-256 is 32 bytes).
        const int MaxHash = 64;
        var hash = stackalloc byte[MaxHash];

        foreach (var algorithm in new[] { "SHA256", null })
        {
            if (!CryptCATAdminAcquireContext2(out var admin, IntPtr.Zero, algorithm, IntPtr.Zero, 0))
            {
                continue;
            }

            try
            {
                using var file = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var handle = file.DangerousGetHandle();

                uint size = 0;
                CryptCATAdminCalcHashFromFileHandle2(admin, handle, ref size, null, 0);

                if (size == 0 || size > MaxHash)
                {
                    continue;
                }

                if (!CryptCATAdminCalcHashFromFileHandle2(admin, handle, ref size, hash, 0))
                {
                    continue;
                }

                var catalog = CryptCATAdminEnumCatalogFromHash(admin, hash, size, 0, IntPtr.Zero);

                if (catalog == IntPtr.Zero)
                {
                    continue;
                }

                try
                {
                    var catalogFile = new CatalogFileInfo { Size = (uint)sizeof(CatalogFileInfo) };

                    if (!CryptCATCatalogInfoFromContext(catalog, ref catalogFile, 0))
                    {
                        continue;
                    }

                    var tag = Convert.ToHexString(new ReadOnlySpan<byte>(hash, (int)size));
                    var catalogPath = Marshal.StringToHGlobalUni(new string(catalogFile.CatalogFile));
                    var tagPointer = Marshal.StringToHGlobalUni(tag);
                    var memberPath = Marshal.StringToHGlobalUni(path);
                    var info = Marshal.AllocHGlobal(Marshal.SizeOf<WintrustCatalogInfo>());

                    try
                    {
                        Marshal.StructureToPtr(new WintrustCatalogInfo
                        {
                            Size = (uint)Marshal.SizeOf<WintrustCatalogInfo>(),
                            CatalogFilePath = catalogPath,
                            MemberTag = tagPointer,
                            MemberFilePath = memberPath,
                            MemberFile = handle,
                            CalculatedFileHash = (IntPtr)hash,
                            CalculatedFileHashSize = size,
                            CatAdmin = admin,
                        }, info, false);

                        return Verify(ChoiceCatalog, info);
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(info);
                        Marshal.FreeHGlobal(memberPath);
                        Marshal.FreeHGlobal(tagPointer);
                        Marshal.FreeHGlobal(catalogPath);
                    }
                }
                finally
                {
                    CryptCATAdminReleaseCatalogContext(admin, catalog, 0);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                break;
            }
            finally
            {
                CryptCATAdminReleaseContext(admin, 0);
            }
        }

        return (TrustENoSignature, null);
    }

    private static (int Result, string? Signer) Verify(uint choice, IntPtr info)
    {
        var data = new WintrustData
        {
            Size = (uint)Marshal.SizeOf<WintrustData>(),
            UiChoice = UiNone,
            RevocationChecks = RevokeNone,
            UnionChoice = choice,
            Info = info,
            StateAction = StateActionVerify,
            ProviderFlags = RevocationCheckNone | CacheOnlyUrlRetrieval,
        };
        var action = GenericVerifyV2;

        var result = WinVerifyTrust(new IntPtr(-1), ref action, ref data);

        try
        {
            return (result, result == 0 ? SignerOf(data.StateData) : null);
        }
        finally
        {
            data.StateAction = StateActionClose;
            WinVerifyTrust(new IntPtr(-1), ref action, ref data);
        }
    }

    // The leaf certificate of the first signer, by its display name.
    private static unsafe string? SignerOf(IntPtr state)
    {
        var provider = WTHelperProvDataFromStateData(state);

        if (provider == IntPtr.Zero)
        {
            return null;
        }

        var signer = WTHelperGetProvSignerFromChain(provider, 0, 0, 0);

        if (signer == IntPtr.Zero)
        {
            return null;
        }

        // CRYPT_PROVIDER_SGNR: cbStruct, a FILETIME, csCertChain, then pasCertChain.
        var chain = Marshal.ReadIntPtr(signer, 16);

        if (chain == IntPtr.Zero)
        {
            return null;
        }

        // CRYPT_PROVIDER_CERT: cbStruct, then pCert.
        var certificate = Marshal.ReadIntPtr(chain, IntPtr.Size);

        if (certificate == IntPtr.Zero)
        {
            return null;
        }

        const int Size = 256;
        var name = stackalloc char[Size];
        var length = CertGetNameStringW(certificate, CertNameSimpleDisplayType, 0, IntPtr.Zero, name, Size);

        return length > 1 ? new string(name, 0, (int)length - 1) : null;
    }

    private static readonly Guid GenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
    private const uint UiNone = 2;
    private const uint RevokeNone = 0;
    private const uint ChoiceFile = 1;
    private const uint ChoiceCatalog = 2;
    private const uint StateActionVerify = 1;
    private const uint StateActionClose = 2;
    private const uint RevocationCheckNone = 0x10;
    private const uint CacheOnlyUrlRetrieval = 0x1000;
    private const uint CertNameSimpleDisplayType = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct WintrustFileInfo
    {
        public uint Size;
        public IntPtr FilePath;
        public IntPtr File;
        public IntPtr KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WintrustCatalogInfo
    {
        public uint Size;
        public uint CatalogVersion;
        public IntPtr CatalogFilePath;
        public IntPtr MemberTag;
        public IntPtr MemberFilePath;
        public IntPtr MemberFile;
        public IntPtr CalculatedFileHash;
        public uint CalculatedFileHashSize;
        public IntPtr CatalogContext;
        public IntPtr CatAdmin;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WintrustData
    {
        public uint Size;
        public IntPtr PolicyCallbackData;
        public IntPtr SipClientData;
        public uint UiChoice;
        public uint RevocationChecks;
        public uint UnionChoice;
        public IntPtr Info;
        public uint StateAction;
        public IntPtr StateData;
        public IntPtr UrlReference;
        public uint ProviderFlags;
        public uint UiContext;
        public IntPtr SignatureSettings;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private unsafe struct CatalogFileInfo
    {
        public uint Size;
        public fixed char CatalogFile[260];
    }

    [LibraryImport("wintrust.dll")]
    private static partial int WinVerifyTrust(IntPtr window, ref Guid action, ref WintrustData data);

    [LibraryImport("wintrust.dll", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptCATAdminAcquireContext2(out IntPtr admin, IntPtr subsystem, string? hashAlgorithm, IntPtr strongHashPolicy, uint flags);

    [LibraryImport("wintrust.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool CryptCATAdminCalcHashFromFileHandle2(IntPtr admin, IntPtr file, ref uint hashSize, byte* hash, uint flags);

    [LibraryImport("wintrust.dll")]
    private static unsafe partial IntPtr CryptCATAdminEnumCatalogFromHash(IntPtr admin, byte* hash, uint hashSize, uint flags, IntPtr previous);

    [LibraryImport("wintrust.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptCATCatalogInfoFromContext(IntPtr catalog, ref CatalogFileInfo info, uint flags);

    [LibraryImport("wintrust.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptCATAdminReleaseCatalogContext(IntPtr admin, IntPtr catalog, uint flags);

    [LibraryImport("wintrust.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptCATAdminReleaseContext(IntPtr admin, uint flags);

    [LibraryImport("wintrust.dll")]
    private static partial IntPtr WTHelperProvDataFromStateData(IntPtr state);

    [LibraryImport("wintrust.dll")]
    private static partial IntPtr WTHelperGetProvSignerFromChain(IntPtr provider, uint signerIndex, int counterSigner, uint counterSignerIndex);

    [LibraryImport("crypt32.dll")]
    private static unsafe partial uint CertGetNameStringW(IntPtr certificate, uint type, uint flags, IntPtr typeParameter, char* name, uint nameLength);
}
