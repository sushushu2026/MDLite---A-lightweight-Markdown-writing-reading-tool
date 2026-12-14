'use strict';
const types=['NOTE','TIP','WARNING','IMPORTANT','CAUTION'];
let transient,assetId=0;
function hidePopup(){
    transient?.remove();transient=null;
}
document.addEventListener('pointerdown',e=>{if(!transient?.contains(e.target))hidePopup()},true);
function popup(rect){
    hidePopup();const el=transient=box(document.body,'fx floating');el.hidden=false;
    if(rect){
        el.style.left=Math.max(6,Math.min(innerWidth-290,rect.left))+'px';
        el.style.top=Math.max(4,Math.min(innerHeight-290,rect.bottom+5))+'px';
    }else el.classList.add('palette');
    return el;
}
function choose(items,rect,filter=''){
    const el=popup(rect),input=document.createElement('input'),list=document.createElement('nav');
    if(!rect){input.placeholder='搜索命令 · 输入名称、英文或拼音首字母';el.append(input)}
    el.append(list);
    let index=0;
    function show(text){
        index=0;list.replaceChildren();
        const chars=[...text.toLowerCase().replace(/\s/g,'')];
        const score=([name,keys])=>(name+keys).toLowerCase().includes(chars.join(''))?1:0;
        for(const [name,keys,fn] of [...items].sort((a,b)=>score(b)-score(a))){
            let pos=-1;const s=(name+keys).toLowerCase();
            if(!chars.every(c=>(pos=s.indexOf(c,pos+1))>=0))continue;
            const row=action(list,name,()=>{hidePopup();fn()},name,'row');
            row.onmousedown=e=>e.preventDefault();
        }
        if(!list.childElementCount)list.textContent='没有匹配项';
        list.firstElementChild?.classList.add('on');
    }
    el.key=e=>{
        if(!['ArrowUp','ArrowDown','Enter'].includes(e.key)||e.isComposing)return;
        e.stopImmediatePropagation();e.preventDefault();
        const rows=list.children;if(!rows.length)return;
        if(e.key==='Enter')return rows[index].click();
        rows[index].classList.remove('on');index=(index+(e.key==='ArrowDown'?1:-1)+rows.length)%rows.length;
        rows[index].classList.add('on');rows[index].scrollIntoView({block:'nearest'});
    };
    input.oninput=()=>show(input.value);show(filter);if(!rect)input.focus();
}
const globals=[
 ['新建文档 · 模板','xj new','new'],['新建未命名草稿','cg draft','draft'],['打开文件','dk open','open'],
 ['浅色主题','qs light','light'],['暗色主题','as dark','dark'],['跟随系统','gsxt system','system'],['切换同步滚动','tbgd sync','sync']
];
function palette(p){
    const items=globals.map(([name,k,id])=>[name,k,()=>send(id,p.n)]);
    if(p.loaded)items.push([p.editing?'切换纯阅读':'切换即时编辑','cyd jsbj edit read',()=>mode(p,!p.editing)],
        ['全部折叠','qbzd fold',()=>p.foldAll(true)],['全部展开','qbzk unfold',()=>p.foldAll(false)],
        ['查找','cz find',()=>p.find(false)],['保存','bc save',()=>send('save',p.n)],
        ['复制完整路径','fzlj path',()=>{if(p.path)send('copyPath',p.n)}],['在资源管理器中定位','dw folder explorer',()=>{if(p.path)send('reveal',p.n)}]);
    choose(items.concat(p.extraCommands||[]));
}
window.addEventListener('keydown',e=>{
    if(viewer||main.inert)return;
    if(e.key==='Escape')hidePopup();
    if(e.ctrlKey&&e.shiftKey&&e.code==='KeyP'){e.preventDefault();e.stopImmediatePropagation();palette(panes[active]);return}
    transient?.key?.(e);
},true);
function writing(p){
    p.menu('命令面板  Ctrl+Shift+P',()=>palette(p));
    p.decorate=a=>{
        for(const b of a.querySelectorAll('blockquote')){
            const node=b.querySelector('p')||b;
            const m=node.textContent.trim().match(/^\[!(NOTE|TIP|WARNING|IMPORTANT|CAUTION)\][+-]?/i);
            if(m){
                b.dataset.note=m[1].toLowerCase();
                if(!p.editing&&node.firstChild?.nodeType===3){
                    node.firstChild.data=node.firstChild.data.replace(m[0],m[1]);
                    b.dataset.styled='1';
                }
            }else if(!b.dataset.styled)delete b.dataset.note;
        }
    };
    function put(range,content){
        if(!p.editing||!scroller(p).contains(range.commonAncestorContainer))return p.hint('请重新选择插入位置');
        const parts=markedRange(p,range);if(!parts)return p.hint('请选择正文位置');
        const [before,,after]=parts,md=before+content+after;
        checkpoint(p);renderCommand(p,md,scroller(p).scrollTop,[before.length+content.length,0]);mark(p,md);
    }
    const pending=new Map();
    async function imageFile(range,file){
        const id=++assetId,version=p.version;
        const data={id};
        if(file){
            data.ext='.'+(file.type.split('/')[1]?.split('+')[0]||file.name.split('.').pop());
            const reader=new FileReader();
            data.bytes=await new Promise((resolve,reject)=>{reader.onload=()=>resolve(reader.result.split(',')[1]);reader.onerror=reject;reader.readAsDataURL(file)});
        }
        if(p.version!==version||!p.editing)return;
        pending.set(id,range);send('image',p.n,data);
    }
    host.addEventListener('message',({data:m})=>{
        if(m.pane!==p.n||!pending.has(m.id))return;
        if(m.type==='asset')put(pending.get(m.id),'![]('+m.url+')');
        if(m.type==='assetEnd')pending.delete(m.id);
    });
    p.insert=(id,r=selectionRange(p))=>{
        if(id==='callout')return choose(types.map(t=>[t,'',()=>put(r,'\n\n> [!'+t+']\n> 提示内容\n\n')]),r.getBoundingClientRect());
        const el=popup(),input=document.createElement('input');
        action(el,'选择本地图片…',()=>{hidePopup();imageFile(r).catch(fail)},'','row');
        input.placeholder='https://… 网络图片地址';el.append(input);
        const submit=()=>{
            try{
                const url=new URL(input.value);
                if(!['https:','http:'].includes(url.protocol))throw Error();
                hidePopup();put(r,'![]('+url.href.replaceAll('(','%28').replaceAll(')','%29')+')');
            }catch{input.setCustomValidity('请输入有效的图片网址');input.reportValidity()}
        };
        action(el,'插入网络图片',submit);input.onkeydown=e=>{if(e.key==='Enter')submit()};input.focus();
    };
    p.imageDrag=e=>{
        if(!p.editing||!p.edit.contains(e.target)||!Array.from(e.dataTransfer.items).some(i=>i.type.startsWith('image/')))return false;
        e.preventDefault();e.stopImmediatePropagation();
        if(e.type==='drop'){
            const r=document.caretRangeFromPoint(e.clientX,e.clientY)||selectionRange(p);
            imageFile(r,Array.from(e.dataTransfer.files).find(f=>f.type.startsWith('image/'))).catch(fail);
        }
        return true;
    };
    p.edit.addEventListener('paste',e=>{
        const data=e.clipboardData,r=selectionRange(p);
        const file=Array.from(data.files).find(f=>f.type.startsWith('image/'));
        if(file){e.preventDefault();e.stopImmediatePropagation();imageFile(r,file).catch(fail);return}
        const text=data.getData('text/plain').trim();
        if(r.collapsed||element(r.startContainer).closest('code,.vditor-ir__preview')||!/^https?:\/\/\S+$/i.test(text)||!URL.canParse(text))return;
        e.preventDefault();e.stopImmediatePropagation();put(r,'['+r.toString().replace(/[[\]]/g,'\\$&')+']('+text.replaceAll('(','%28').replaceAll(')','%29')+')');
    },true);
    p.root.addEventListener('click',e=>{
        if(e.target.tagName!=='IMG'||e.target.closest('a,.chart')||!e.target.naturalWidth)return;
        e.preventDefault();e.stopImmediatePropagation();closeViewer();
        viewer=document.createElement('div');viewer.className='viewer';document.body.append(viewer);
        const close=action(viewer,'关闭  Esc',closeViewer),stage=document.createElement('div');viewer.append(stage);main.inert=true;
        const img=new Image();img.onload=()=>{if(stage.isConnected)diagram(p,stage,img,true)};img.src=e.target.src;close.focus();
    },true);
    const slash=[...Array.from({length:6},(_,i)=>['标题 '+(i+1),'h'+(i+1),'h'+(i+1)]),
        ['插入图片','img image tp','picture'],['插入表格','table bg','table'],['提示块','callout note tsk','callout'],
        ['代码块','code','fence'],['LaTeX 公式','math gs','equation'],['Mermaid 图表','mermaid','mermaid'],
        ['待办清单','todo task','task'],['分割线','rule hr','rule']];
    function slashInput(){
        if(transient?.slash)hidePopup();
        const s=getSelection(),t=s.anchorNode;
        if(!s.isCollapsed||t?.nodeType!==3||!p.edit.contains(t)||t.parentElement.closest('code,td,th'))return;
        const r=s.getRangeAt(0).cloneRange(),block=t.parentElement.closest('p');if(!block)return;
        r.setStart(block,0);
        const match=r.toString().replaceAll('\u200b','').match(/^\s*\/([^/\s]*)$/);if(!match)return;
        const rect=s.getRangeAt(0).getBoundingClientRect();
        choose(slash.map(([label,k,id])=>[label,k,()=>{
            r.deleteContents();r.collapse(true);setSelection(p,r);runCommand(p,id);
        }]),rect,match[1]);transient.slash=true;
    }
    p.edit.addEventListener('input',e=>{if(!e.isComposing)queueMicrotask(slashInput)});
    p.edit.addEventListener('compositionend',()=>queueMicrotask(slashInput));
}
panes.slice(1).forEach(writing);
