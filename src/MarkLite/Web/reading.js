'use strict';
function box(parent,cls,html=''){
    const el=document.createElement('div');el.className=cls;el.innerHTML=html;el.hidden=true;parent.append(el);return el;
}
function action(parent,label,fn,title='',cls=''){
    const b=document.createElement('button');b.type='button';b.textContent=label;b.title=title||label;b.className=cls;b.onclick=fn;parent.append(b);return b;
}
function commitText(p,text){
    checkpoint(p);renderCommand(p,text,scroller(p).scrollTop);mark(p,text);
}
function highlights(){
    const all=new Highlight(),one=new Highlight();
    for(const p of panes.slice(1)){
        for(const r of p.hits||[])all.add(r);
        if(p.hits?.[p.index])one.add(p.hits[p.index]);
    }
    one.priority=1;CSS.highlights.set('results',all);CSS.highlights.set('currentResult',one);
}
function reading(p){
    const root=p.root,header=root.querySelector('header');
    const toc=box(root,'fx'),menu=box(root,'fx'),find=box(root,'fx','<div><input placeholder="查找"><span></span></div><div><input placeholder="替换为"></div>');
    const foot=box(root,'foot','<button></button><em></em><span></span><small></small>');
    const outline=action(header,'☷',()=>{menu.hidden=find.hidden=true;toc.hidden=!toc.hidden;search(false);track()},'文档大纲','aux');
    const more=action(header,'⋯',()=>{menu.hidden=!menu.hidden;toc.hidden=true;closeSearch()},'更多操作','aux');
    header.insertBefore(outline,p.toggle);header.insertBefore(more,p.close);
    const pin=action(toc,'钉住',()=>pin.classList.toggle('on'));
    action(toc,'关闭',()=>toc.hidden=true);
    const list=document.createElement('nav');toc.append(list);
    const entries=new Set(),closed=new Set();
    let heads=[],timer,frame,caseSensitive=false;
    const heading='h1,h2,h3,h4,h5,h6';
    function fold(){
        const a=scroller(p);
        a.querySelectorAll('.tucked').forEach(n=>n.classList.remove('tucked'));
        for(const el of entries){
            const shut=closed.has(el.foldKey);el.classList.toggle('shut',shut);
            if(!shut)continue;
            if(el.matches('li'))el.querySelectorAll(':scope>ul,:scope>ol').forEach(n=>n.classList.add('tucked'));
            else for(let n=el.nextElementSibling;n;n=n.nextElementSibling){
                if(n.matches(heading)&&n.tagName<=el.tagName)break;
                n.classList.add('tucked');
            }
        }
        track();
    }
    p.foldAll=shut=>{refresh();closed.clear();if(shut)for(const el of entries)closed.add(el.foldKey);fold()};
    function reveal(el){
        if(el.closest('.tucked'))p.foldAll(false);
    }
    function track(){
        if(toc.hidden)return;
        const top=scroller(p).getBoundingClientRect().top+45;
        let at=0;
        for(let i=0;i<heads.length;i++){
            if(!heads[i].getClientRects().length)continue;
            if(heads[i].getBoundingClientRect().top>top)break;
            at=i;
        }
        list.querySelector('.on')?.classList.remove('on');
        const row=list.children[at];row?.classList.add('on');
        if(row&&(row.offsetTop<toc.scrollTop||row.offsetTop>toc.scrollTop+toc.clientHeight-28))toc.scrollTop=row.offsetTop-50;
    }
    root.addEventListener('scroll',e=>{
        if(e.target===scroller(p)&&!frame)frame=requestAnimationFrame(()=>{frame=0;track()});
    },true);
    root.addEventListener('pointerdown',e=>{
        const el=e.target.closest('.foldable');if(!entries.has(el))return;
        if(e.clientY-el.getBoundingClientRect().top>25)return;
        const x=e.clientX-el.getBoundingClientRect().left+(el.matches('li')?34:18);
        if(x<0||x>17)return;
        e.preventDefault();e.stopPropagation();select(p.n);
        if(!closed.delete(el.foldKey))closed.add(el.foldKey);fold();
    },true);
    const count=s=>(s.match(/[\p{Script=Han}]|(?:(?!\p{Script=Han})[\p{L}\p{N}])+/gu)||[]).length;
    function stats(){
        if(!p.loaded)return;
        const s=getSelection(),sel=scroller(p).contains(s.anchorNode)?s.toString():'';
        foot.querySelector('span').textContent=(sel?'已选 '+count(sel)+' · ':'')+p.words+' 字';
    }
    document.addEventListener('selectionchange',stats);
    foot.firstChild.onclick=()=>{if(p.path){send('copyPath',p.n);p.hint('已复制路径')}};
    p.hint=msg=>{const em=foot.querySelector('em');em.textContent=msg;clearTimeout(p.tipTimer);p.tipTimer=setTimeout(()=>em.textContent='',2400)};
    function refresh(){
        foot.hidden=more.hidden=outline.hidden=!p.loaded;if(!p.loaded)return;
        const a=scroller(p);
        for(const old of entries)if(old.isConnected&&!old.matches('li:has(>ul,>ol),'+heading))old.classList.remove('foldable','shut');
        entries.clear();list.replaceChildren();
        const seen=new Map();
        heads=[...a.querySelectorAll(heading)].filter(h=>!h.closest('.vditor-ir__preview,.chart'));
        for(const el of [...heads,...a.querySelectorAll('li:has(>ul,>ol)')]){
            let label=el.textContent.replace(/^#+\s*/,'').trim();
            const key=el.tagName+label.slice(0,50),n=seen.get(key)||0;seen.set(key,n+1);
            el.foldKey=key+':'+n;el.classList.add('foldable');entries.add(el);
            if(el.matches('li'))continue;
            const b=action(list,label,()=>{reveal(el);el.scrollIntoView({behavior:'smooth',block:'start'});if(!pin.classList.contains('on'))toc.hidden=true},label,'row');
            b.style.paddingLeft=(6+13*(+el.tagName[1]-1))+'px';
        }
        if(!heads.length)list.textContent='暂无标题';
        fold();p.decorate?.(a);
        const raw=p.history?.text??p.text;
        const text=raw.replace(/!\[[^\]]*\]\([^)]*\)|\]\([^)]*\)/g,' ');
        p.words=count(text);stats();
        foot.firstChild.textContent=p.path?.split(/[\\/]/).slice(-2).join('/')||'未保存草稿';
        foot.firstChild.title=p.path?p.path+' · 点击复制完整路径':'未保存草稿';
        foot.querySelector('small').dataset.time='约 '+Math.ceil(p.words/300)+' 分钟';
        foot.querySelector('small').textContent=' · '+Array.from(raw).length+' 字符 · 约 '+Math.ceil(p.words/300)+' 分钟';
        if(!find.hidden)search(false);
    }
    p.refresh=()=>{clearTimeout(timer);timer=setTimeout(refresh,120)};
    new MutationObserver(p.refresh).observe(p.read,{childList:true,subtree:true});
    const [q,repl]=find.querySelectorAll('input'),[first,second]=find.children;
    function search(jump=true){
        const a=scroller(p);p.hits=[];
        if(!find.hidden&&q.value){
            const regex=new RegExp(q.value.replace(/[.*+?^$()|[\]\\]/g,'\\$&'),caseSensitive?'g':'gi');
            const walk=document.createTreeWalker(a,NodeFilter.SHOW_TEXT);
            const blocks=new Map();
            for(let t;t=walk.nextNode();){
                if(t.parentElement.closest('svg,style,script,.vditor-ir__preview,.vditor-ir__marker,.katex-mathml,.chart,button'))continue;
                const b=t.parentElement.closest('p,h1,h2,h3,h4,h5,h6,td,th,li,pre,blockquote')||a;
                if(!blocks.has(b))blocks.set(b,[]);blocks.get(b).push(t);
            }
            for(const nodes of blocks.values()){
                let i=0,start=0;
                for(const m of nodes.map(t=>t.data).join('').matchAll(regex)){
                    while(start+nodes[i].length<=m.index)start+=nodes[i++].length;
                    const r=new Range();r.setStart(nodes[i],m.index-start);
                    const end=m.index+m[0].length;
                    while(start+nodes[i].length<end)start+=nodes[i++].length;
                    r.setEnd(nodes[i],end-start);p.hits.push(r);
                }
            }
        }
        if(jump||!p.hits[p.index])p.index=0;
        highlights();navigate(0,jump);
    }
    function navigate(step,jump=true){
        const len=p.hits.length;p.index=len?(p.index+step+len)%len:0;
        find.querySelector('span').textContent=(len?p.index+1:0)+' / '+len;
        if(!len||!jump)return;
        const r=p.hits[p.index],a=scroller(p);reveal(r.startContainer.parentElement);
        a.scrollTop+=r.getBoundingClientRect().top-a.getBoundingClientRect().top-a.clientHeight/2;highlights();
    }
    function replace(all){
        if(!p.editing||!p.hits.length||p.busy)return;
        const a=scroller(p),copy=a.cloneNode(true);
        const ranges=(all?p.hits:[p.hits[p.index]]).map(r=>{
            const c=new Range();
            c.setStart(resolvePath(copy,pathFrom(a,r.startContainer)),r.startOffset);
            c.setEnd(resolvePath(copy,pathFrom(a,r.endContainer)),r.endOffset);return c;
        });
        for(const r of ranges.reverse()){r.deleteContents();r.insertNode(document.createTextNode(repl.value))}
        commitText(p,p.editor.vditor.lute.VditorIRDOM2Md(copy.innerHTML));search(false);navigate(0);q.focus();
    }
    function closeSearch(){find.hidden=true;p.hits=[];highlights()}
    p.find=replaceMode=>{
        toc.hidden=menu.hidden=true;find.hidden=false;second.hidden=!p.editing||!replaceMode;
        q.focus();q.select();search();
    };
    q.oninput=()=>search();
    const aa=action(first,'Aa',()=>{caseSensitive=aa.classList.toggle('on');search()},'区分大小写');
    action(first,'↑',()=>navigate(-1),'上一处');action(first,'↓',()=>navigate(1),'下一处');action(first,'×',closeSearch,'关闭');
    action(second,'替换',()=>replace(false));action(second,'全部替换',()=>replace(true));
    find.onkeydown=e=>{if(e.key==='Enter'&&!e.isComposing){e.preventDefault();if(e.target===repl)replace(false);else navigate(e.shiftKey?-1:1)}};
    p.menu=(name,fn)=>action(menu,name,()=>{menu.hidden=true;fn()},name,'row');
    p.menu('查找  Ctrl+F',()=>p.find(false));p.menu('全部折叠',()=>p.foldAll(true));p.menu('全部展开',()=>p.foldAll(false));
    p.menu('复制完整路径',()=>foot.firstChild.click());p.menu('在资源管理器中定位',()=>{if(p.path)send('reveal',p.n)});
    document.addEventListener('pointerdown',e=>{
        if(!toc.contains(e.target)&&!outline.contains(e.target)&&!pin.classList.contains('on'))toc.hidden=true;
        if(!menu.contains(e.target)&&!more.contains(e.target))menu.hidden=true;
    },true);
    p.closeUI=()=>{toc.hidden=menu.hidden=true;closeSearch()};
    p.resetUI=()=>{p.closeUI();closed.clear();q.value=repl.value='';p.refresh()};
    refresh();
}
panes.slice(1).forEach(reading);
document.addEventListener('keydown',e=>{
    const p=panes[active];if(!p.loaded||viewer||main.inert)return;
    if(e.key==='Escape')p.closeUI();
    if((e.ctrlKey||e.metaKey)&&!e.shiftKey&&!e.altKey&&['KeyF','KeyH'].includes(e.code)){
        e.preventDefault();e.stopImmediatePropagation();p.find(e.code==='KeyH');
    }
},true);
