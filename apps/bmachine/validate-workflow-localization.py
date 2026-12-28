import json,re
from pathlib import Path
from xml.etree import ElementTree as ET
base=Path('D:/#DATA ABENG/#PROJECT/mono/apps/bmachine/src/BMachine.UI')
cat=json.loads((base/'Localization/workflow-ui.json').read_text(encoding='utf-8'))
keys={k for d in cat.values() for k in d}
print('locales',list(cat), 'key counts',[len(cat[x]) for x in cat])
print('parity',set(cat['en-US'])==set(cat['id-ID']))
for p in [base/'Views/MantraDataView.axaml',base/'Views/Dialogs/MantraData/RobotPlanWindow.axaml',base/'Views/Dialogs/MantraData/ProcessPsdWindow.axaml',base/'Views/Dialogs/MantraData/TransformWindow.axaml']:
 ET.parse(p)
 text=p.read_text(encoding='utf-8')
 found=set(re.findall(r'\{loc:Loc Key=([^}]+)\}',text))
 print(p.name,'loc refs',len(found),'missing',sorted(found-keys))
 print('remaining literal labels:')
 for val in re.findall(r'\b(?:Text|Content|Header|Title|Watermark|ToolTip\.Tip|AutomationProperties\.Name|FallbackValue)="([^"]*)"',text):
  if val and '{' not in val and not val.isdigit(): print(' ',val)
