"""Read-only IL2CPP v31 metadata survey. No game code is executed or changed.

Layout reference: Perfare/Il2CppDumper MetadataClass.cs (MIT).
This is a metadata table reader, not a native method/signature resolver.
"""
import argparse
import hashlib
import json
import re
import struct
from pathlib import Path


def survey(path):
    data = path.read_bytes()
    magic, version = struct.unpack_from('<II', data)
    if (magic, version) != (0xFAB11BAF, 31):
        raise ValueError(f'Unsupported metadata: {magic:#x}, version {version}')
    tables = {}
    names = ['string_literals', 'literal_data', 'strings', 'events', 'properties',
             'methods', 'parameter_defaults', 'field_defaults', 'default_data',
             'marshaled_sizes', 'parameters', 'fields', 'generic_parameters',
             'generic_constraints', 'generic_containers', 'nested_types',
             'interfaces', 'vtable_methods', 'interface_offsets', 'types', 'images']
    for i, name in enumerate(names):
        offset, size = struct.unpack_from('<II', data, 8 + i * 8)
        if offset + size > len(data):
            raise ValueError(f'Table outside file: {name}')
        tables[name] = (offset, size)

    def rows(name, fmt):
        start, size = tables[name]
        stride = struct.calcsize(fmt)
        if size % stride:
            raise ValueError(f'Invalid {name} stride {stride}')
        return list(struct.iter_unpack(fmt, data[start:start + size]))

    def string(index):
        start, size = tables['strings']
        if not 0 <= index < size:
            raise ValueError(f'Invalid string index: {index}')
        end = data.find(b'\0', start + index, start + size)
        if end < 0:
            raise ValueError('Unterminated string')
        return data[start + index:end].decode('utf-8')

    types = rows('types', '<16i8H2I')
    methods = rows('methods', '<7i4H')
    fields = rows('fields', '<3i')
    parameters = rows('parameters', '<3i')
    images = rows('images', '<10i')
    owners = {}
    for image in images:
        name = string(image[0])
        if image[2] < 0 or image[2] + image[3] > len(types):
            raise ValueError('Invalid image type range')
        for index in range(image[2], image[2] + image[3]):
            owners[index] = name
    byval = {t[2]: (string(t[1]) + '.' + string(t[0])).strip('.') for t in types}
    for index, t in enumerate(types):
        string(t[0]); string(t[1])
        for start, count, length in [(t[9], t[16], len(methods)), (t[8], t[18], len(fields))]:
            if count and (start < 0 or start + count > length):
                raise ValueError(f'Invalid member range on type {index}')
        for m in methods[t[9]:t[9] + t[16]] if t[16] else []:
            if m[1] != index or m[6] & 0xFF000000 != 0x06000000:
                raise ValueError(f'Invalid method ownership/token on {index}')
            string(m[0])
            if m[10] and (m[4] < 0 or m[4] + m[10] > len(parameters)):
                raise ValueError('Invalid parameter range')
    pattern = re.compile(r'death|corpse|resurrect|reviv|raisedead|raise.*action|faction|allegian|summon|companion|minion|enemy|aggro|hostil|friendly|team|health|npcapi|characterapi|characterai|entityprototype|spawn', re.I)
    selected = []
    for index, t in enumerate(types):
        name, ns = string(t[0]), string(t[1])
        image = owners.get(index, '')
        if image not in ['__forsaken.dll', 'Assembly-CSharp.dll', 'moon.quantum.forsaken.dll', '__moonCore.dll']:
            continue
        type_methods = methods[t[9]:t[9] + t[16]] if t[16] else []
        if not pattern.search(name) and not any(re.search(r'RaiseDead|RaiseCorpse|Resurrect|Revive|SetTeam|ChangeTeam|RaiseMinion', string(m[0]), re.I) for m in type_methods):
            continue
        member_methods = []
        for mi in range(t[9], t[9] + t[16]) if t[16] else []:
            m = methods[mi]
            params = [{'name': string(p[0]), 'type_index': p[2], 'type_definition_if_direct': byval.get(p[2])}
                      for p in parameters[m[4]:m[4] + m[10]]] if m[10] else []
            member_methods.append({'name': string(m[0]), 'token': hex(m[6]), 'metadata_index': mi,
                                   'return_type_index': m[2], 'return_definition_if_direct': byval.get(m[2]),
                                   'parameters': params, 'flags': hex(m[7])})
        member_fields = [{'name': string(f[0]), 'type_index': f[1]} for f in fields[t[8]:t[8] + t[18]]] if t[18] else []
        selected.append({'type': (ns + '.' + name).strip('.'), 'image': image, 'type_index': index,
                         'token': hex(t[25]), 'methods': member_methods, 'fields': member_fields})
    return {'metadata_version': version, 'sha256': hashlib.sha256(data).hexdigest(),
            'validation': 'All type names, image ranges, method ownership/tokens and member ranges checked',
            'limitations': 'No native bodies, runtime type table, call timing or hook compatibility resolved. Direct type-definition matches are hints; unresolved indices are not signatures.',
            'counts': {'types': len(types), 'methods': len(methods), 'images': len(images)},
            'images': [string(i[0]) for i in images], 'candidates': selected}


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('metadata', type=Path)
    parser.add_argument('--output', required=True, type=Path)
    args = parser.parse_args()
    result = survey(args.metadata)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding='utf-8')
    print(json.dumps({'counts': result['counts'], 'candidate_types': len(result['candidates']), 'output': str(args.output)}))
