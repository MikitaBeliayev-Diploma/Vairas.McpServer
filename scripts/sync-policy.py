from pathlib import Path
import sys

# The canonical policy sources live in ../security. Each contract is one type per file, so a policy is a set of files.
root = Path(__file__).resolve().parents[1]
services = ['Authentication', 'Gateway', 'UserManagement', 'SchoolManagement', 'Scheduling', 'LearningTracking', 'VehicleManagement', 'McpServer']
READ_PREVIEW = ['DelegatedContext.cs', 'ReadPreviewDelegation.cs']
CONFIRMED = ['LessonAction.cs', 'LessonActionBinding.cs', 'LessonActionReceipt.cs', 'LessonActions.cs', 'LessonAuthorization.cs', 'LessonAuthorizationQuery.cs']

# Services brought to Documentation/Backend/CONVENTIONS.md keep each policy in its own folder under Security/ and in
# the namespace of that folder. Such a copy may differ from the canonical source in the names of the two shared
# namespaces and nowhere else.
BY_TOPIC = ['UserManagement', 'VehicleManagement', 'Authentication', 'ChatBackend', 'LearningTracking', 'SchoolManagement', 'Scheduling', 'Gateway']
TOPICS = ['Delegation', 'ConfirmedActions']
# Services whose confirmed lesson actions are used by the business layer keep that policy in the Business project.
CONFIRMED_IN_BUSINESS = ['ChatBackend', 'Scheduling', 'McpServer']


def project_of(service, topic):
    """The project of a service that holds a policy."""
    business = topic == 'ConfirmedActions' and service in CONFIRMED_IN_BUSINESS
    return f'Vairas.{service}.Business' if business else f'Vairas.{service}'


def copies(service, project, topic, names):
    """Each copy of a policy in one project: its file and the bytes it must hold."""
    security = root.parent / f'Vairas.{service}' / project / 'Security'
    for name in names:
        source = (root / 'security' / name).read_bytes()
        if service not in BY_TOPIC:
            yield security / name, source
            continue
        assert f'namespace Vairas.{topic};'.encode() in source, name
        for shared in TOPICS:
            source = source.replace(f'Vairas.{shared}'.encode(), f'{project_of(service, shared)}.Security.{shared}'.encode())
        yield security / topic / name, source


def sync(label, topic, names, projects):
    for service, project in projects:
        for file, expected in copies(service, project, topic, names):
            if '--write' in sys.argv:
                file.parent.mkdir(parents=True, exist_ok=True)
                file.write_bytes(expected)
            assert file.read_bytes() == expected, file
    print(f'{label}: PASS')


sync('ReadPreviewV1 policy copies', 'Delegation', READ_PREVIEW, [(n, f'Vairas.{n}') for n in services])
sync('ConfirmedLessonActionsV1 contract copies', 'ConfirmedActions', CONFIRMED,
     [(n, project_of(n, 'ConfirmedActions')) for n in services + ['ChatBackend']])
