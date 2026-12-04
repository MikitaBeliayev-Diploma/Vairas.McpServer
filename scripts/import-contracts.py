"""Freeze exact current owner success schemas; no edits to external Documentation."""
from pathlib import Path
import hashlib
import json
import sys

root = Path(__file__).resolve().parents[1]
schemas = {}; sources = []
definitions = [
    ('get_my_enrollments', 'SchoolManagement', 'school-management', '/api/v1/users/me/enrollments', 'get', 'enrollments'),
    ('get_my_lessons', 'Scheduling', 'scheduling', '/api/v1/users/me/lessons', 'get', 'lessons'),
    ('get_student_training_progress', 'LearningTracking', 'learning-tracking', '/api/v1/student-trainings/{enrollmentId}/progress', 'get', None),
    ('find_available_lessons', 'Scheduling', 'scheduling', '/api/v1/schools/{schoolId}/availability', 'get', None),
    ('preview_lesson_booking', 'Scheduling', 'scheduling', '/api/v1/lessons/booking-previews', 'post', None),
    ('preview_lesson_rescheduling', 'Scheduling', 'scheduling', '/api/v1/lessons/{lessonId}/rescheduling-previews', 'post', None),
]
for name, service, stem, path, method, wrapper in definitions:
    file = root.parent / f'Vairas.{service}/api/{stem}.openapi.json'
    # Hash LF-normalized bytes so Windows (autocrlf) and Linux CI checkouts produce the same manifest.
    raw = file.read_bytes().replace(b'\r\n', b'\n'); document = json.loads(raw.decode('utf-8-sig'))
    def inline(node):
        if isinstance(node, list): return [inline(v) for v in node]
        if not isinstance(node, dict): return node
        if '$ref' in node:
            target = document
            for part in node['$ref'].removeprefix('#/').split('/'): target = target[part]
            return inline(target)
        return {k: inline(v) for k, v in node.items()}
    schema = inline(document['paths'][path][method]['responses']['200']['content']['application/json']['schema'])
    if wrapper: schema = {'type': 'object', 'required': [wrapper], 'properties': {wrapper: schema}, 'additionalProperties': False}
    schemas[name] = schema
    sources.append({'tool': name, 'path': str(file.relative_to(root.parent)).replace('\\','/'), 'sha256': hashlib.sha256(raw).hexdigest()})
# get_school_resources is composed by the MCP server from four owner lists and projected to names and identifiers, so its
# schema is written here; the owner documents it depends on are still hashed and must contain the routes it reads.
composite = [('SchoolManagement', 'school-management', ['/api/v1/schools/{schoolId}/branches', '/api/v1/schools/{schoolId}/groups', '/api/v1/schools/{schoolId}/people']),
             ('VehicleManagement', 'vehicle-management', ['/api/v1/schools/{schoolId}/vehicles'])]
for service, stem, paths in composite:
    file = root.parent / f'Vairas.{service}/api/{stem}.openapi.json'
    raw = file.read_bytes().replace(b'\r\n', b'\n'); document = json.loads(raw.decode('utf-8-sig'))
    assert all('get' in document['paths'][path] for path in paths), f'{file}: owner route missing'
    sources.append({'tool': 'get_school_resources', 'path': str(file.relative_to(root.parent)).replace('\\','/'), 'sha256': hashlib.sha256(raw).hexdigest()})
uuid = {'type': 'string', 'format': 'uuid'}; text = {'type': ['null', 'string']}; nullable_uuid = {'type': ['null', 'string'], 'format': 'uuid'}
strings = {'type': 'array', 'items': {'type': 'string'}}
def obj(props, required): return {'type': 'object', 'required': required, 'properties': props, 'additionalProperties': False}
def array(item, nullable=False): return {'type': ['null', 'array'] if nullable else 'array', 'maxItems': 40, 'items': item}
schemas['get_school_resources'] = obj({
    'branches': array(obj({'branchId': uuid, 'name': text, 'city': text, 'status': text}, ['branchId', 'name', 'city', 'status'])),
    'groups': array(obj({'groupId': uuid, 'branchId': nullable_uuid, 'name': text, 'categoryCode': text}, ['groupId', 'branchId', 'name', 'categoryCode'])),
    'people': array(obj({'userId': uuid, 'firstName': text, 'lastName': text, 'roles': strings, 'studentId': nullable_uuid, 'teacherId': nullable_uuid},
                        ['userId', 'firstName', 'lastName', 'roles', 'studentId', 'teacherId']), nullable=True),
    'vehicles': array(obj({'vehicleId': uuid, 'branchId': nullable_uuid, 'registrationNumber': text, 'manufacturer': text, 'model': text, 'transmission': text,
                           'status': text, 'categories': strings, 'teacherIds': {'type': 'array', 'items': uuid}},
                          ['vehicleId', 'branchId', 'registrationNumber', 'manufacturer', 'model', 'transmission', 'status', 'categories', 'teacherIds']), nullable=True),
    'unavailable': {'type': 'array', 'items': {'enum': ['branches', 'groups', 'people', 'vehicles']}},
}, ['branches', 'groups', 'people', 'vehicles', 'unavailable'])
payload = (json.dumps(schemas, ensure_ascii=False, indent=2)+'\n').encode('utf-8')
targets = [root / 'Vairas.McpServer.Business/Contracts/tool-outputs.json', root.parent / 'Vairas.ChatBackend/Vairas.ChatBackend/Contracts/tool-outputs.json']
for target in targets:
    if '--write' in sys.argv: target.parent.mkdir(parents=True, exist_ok=True); target.write_bytes(payload)
    assert target.read_bytes().replace(b'\r\n', b'\n') == payload, f'Owner contract drift: {target}'
manifest = {'sources': sources, 'outputContractSha256': hashlib.sha256(payload).hexdigest()}
if '--write' in sys.argv: (root/'source-manifest.json').write_text(json.dumps(manifest,indent=2)+'\n',encoding='utf-8')
else: assert json.loads((root/'source-manifest.json').read_text(encoding='utf-8-sig')) == manifest, 'Owner API source hash drift'
print('Seven tool output schemas (six frozen owner schemas, one composed) and Chat/MCP copies: PASS')
