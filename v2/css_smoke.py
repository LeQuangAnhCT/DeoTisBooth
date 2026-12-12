"""CSS contract: syntax, selector validity, shared imports, variables, static styles."""
from pathlib import Path
from html.parser import HTMLParser
import re
import tinycss2
import cssselect2
root=Path(__file__).resolve().parent/"wwwroot"
paths=[root/"theme.css",*sorted((root/"styles").glob("*.css"))]
text="\n".join(p.read_text(encoding="utf-8") for p in paths)
tokens=set(re.findall(r"(--[\w-]+)\s*:",text))
used=set(re.findall(r"var\((--[\w-]+)",text))
assert not used-tokens,used-tokens
imports=re.findall(r'@import\s+url\("([^"]+)"\)',paths[0].read_text(encoding="utf-8"))
assert len(imports)==len(paths)-1
assert {(root/x.lstrip("/")).resolve() for x in imports}=={p.resolve() for p in paths[1:]}
count=0
def check(rules,location):
    global count
    seen=set()
    for rule in rules:
        assert rule.type!="error",(location,rule)
        if rule.type=="at-rule":
            if rule.lower_at_keyword=="keyframes":
                for frame in tinycss2.parse_rule_list(rule.content,skip_whitespace=True,skip_comments=True):
                    assert frame.type=="qualified-rule",(location,frame)
                    assert all(d.type=="declaration" for d in tinycss2.parse_declaration_list(frame.content,skip_whitespace=True,skip_comments=True)),location
            elif rule.lower_at_keyword=="media":
                check(tinycss2.parse_rule_list(rule.content,skip_whitespace=True,skip_comments=True),location+" media")
            else:
                assert rule.lower_at_keyword=="import",(location,rule.lower_at_keyword)
            continue
        sel=tinycss2.serialize(rule.prelude).strip()
        # cssselect2 is an HTML matcher, not a browser: it lacks ::backdrop.
        # Chromium verifies the original selector separately in ui_smoke.py.
        cssselect2.compile_selector_list(sel.replace('::backdrop',''))
        assert sel not in seen,(location,"Duplicate selector",sel)
        seen.add(sel);count+=1
        props=set()
        for d in tinycss2.parse_declaration_list(rule.content,skip_whitespace=True,skip_comments=True):
            assert d.type=="declaration",(location,sel,d)
            assert d.name not in props,(location,sel,d.name)
            props.add(d.name)
for path in paths:
    check(tinycss2.parse_stylesheet(path.read_text(encoding="utf-8"),skip_whitespace=True,skip_comments=True),str(path))
class Page(HTMLParser):
    def __init__(self):
        super().__init__();self.ids=set();self.css=[]
    def handle_starttag(self,tag,attrs):
        a=dict(attrs)
        assert "style" not in a and tag!="style",(tag,"Inline CSS")
        if "id" in a:
            assert a["id"] not in self.ids,a["id"]
            self.ids.add(a["id"])
        if tag=="link" and a.get("rel")=="stylesheet":self.css.append(a.get("href"))
for path in root.glob("*.html"):
    p=Page();p.feed(path.read_text(encoding="utf-8"));assert p.css==["/theme.css"]
for path in root.glob("*.js"):
    assert not re.search(r"\.style\.(?!backgroundColor\b|backgroundImage\b)\w+\s*=",path.read_text(encoding="utf-8")),path
print(f"PASS CSS static: {len(paths)} files, {count} rules, {len(tokens)} tokens, shared entry point, no static inline CSS")
