"""Minimal PReg (registry.pol) reader/writer. Format: 'PReg' + uint32 version(1), then entries
[key;value;type;size;data] where key/value are UTF-16LE NUL-terminated strings, ';' '[' ']' are UTF-16LE chars,
type/size are uint32 LE, data is raw bytes."""
import struct
SIG=b'PReg'; VER=1
TYPES={0:'REG_NONE',1:'REG_SZ',2:'REG_EXPAND_SZ',3:'REG_BINARY',4:'REG_DWORD',5:'REG_DWORD_BIG_ENDIAN',7:'REG_MULTI_SZ',11:'REG_QWORD'}
def _readstr(b,i):
    j=i
    while b[j:j+2]!=b'\x00\x00': j+=2
    return b[i:j].decode('utf-16-le'), j+2
def read(path):
    b=open(path,'rb').read()
    assert b[:4]==SIG and struct.unpack('<I',b[4:8])[0]==VER, 'bad PReg header'
    i=8; out=[]
    while i<len(b):
        assert b[i:i+2]=='['.encode('utf-16-le'),f'expected [ at {i}'; i+=2
        key,i=_readstr(b,i); assert b[i:i+2]==b';\x00'; i+=2
        val,i=_readstr(b,i); assert b[i:i+2]==b';\x00'; i+=2
        typ=struct.unpack('<I',b[i:i+4])[0]; i+=4; assert b[i:i+2]==b';\x00'; i+=2
        size=struct.unpack('<I',b[i:i+4])[0]; i+=4; assert b[i:i+2]==b';\x00'; i+=2
        data=b[i:i+size]; i+=size
        assert b[i:i+2]==']'.encode('utf-16-le'),f'expected ] at {i}'; i+=2
        out.append((key,val,typ,data))
    return out
def write(path,entries):
    o=bytearray(SIG+struct.pack('<I',VER))
    for key,val,typ,data in entries:
        o+='['.encode('utf-16-le')+(key+'\0').encode('utf-16-le')+b';\x00'+(val+'\0').encode('utf-16-le')+b';\x00'
        o+=struct.pack('<I',typ)+b';\x00'+struct.pack('<I',len(data))+b';\x00'+bytes(data)+']'.encode('utf-16-le')
    open(path,'wb').write(bytes(o))
def decode(typ,data):
    if typ==4 and len(data)==4: return struct.unpack('<I',data)[0]
    if typ==11 and len(data)==8: return struct.unpack('<Q',data)[0]
    if typ in (1,2): return data.decode('utf-16-le').rstrip('\0')
    if typ==7: return [s for s in data.decode('utf-16-le').split('\0') if s]
    return data.hex()
def sz(s): return (s+'\0').encode('utf-16-le')
def dword(n): return struct.pack('<I',n)
