'use strict';
let automatic=false,peekId=0,peekTimer,leaveTimer,peekCard;
function leaveLink(){
    clearTimeout(peekTimer);clearTimeout(leaveTimer);peekId++;
    peekCard?.remove();peekCard=null;
}
function localFeatures(p){
    p.banner=box(p.root,'notice','<span></span>');p.format.before(p.banner);
    action(p.banner,'重新加载',()=>send('reload',p.n),'丢弃未保存的修改并重新读取文件');
    action(p.banner,'忽略',()=>{p.banner.hidden=true;p.hint('已保留编辑，自动保存暂停')});
    const reset=p.resetUI;
    p.resetUI=()=>{reset();p.banner.hidden=true;clearTimeout(p.autotimer);leaveLink()};
    p.extraCommands=[];
    for(const [name,key,id] of [['导出为 PDF','dc pdf export','pdf'],['复制为富文本','fzfwb rich copy','richCopy']]){
        const fn=()=>send(id,p.n);
        p.menu(name,fn);p.extraCommands.push([name,key,fn]);
    }
    const toggle=()=>send('toggleAuto',p.n),btn=p.menu('自动保存',toggle);
    const option=['开启自动保存','zdbc autosave',toggle];p.extraCommands.push(option);
    p.autoLabel=()=>{option[0]=btn.textContent=(automatic?'关闭':'开启')+'自动保存'};
    p.schedule=changed=>{
        clearTimeout(p.autotimer);
        if(automatic&&changed&&p.path)p.autotimer=setTimeout(()=>{
            if(!p.dot.hidden&&!p.composing&&!p.busy)send('autosave',p.n);
            else if(!p.dot.hidden)p.schedule(true);
        },1500);
    };
    p.edit.addEventListener('compositionstart',()=>p.composing=true,true);
    p.edit.addEventListener('compositionend',()=>{p.composing=false;p.schedule(true)},true);
    p.root.addEventListener('mouseover',e=>{
        const link=e.target.closest(linkSelector);if(!link||link.contains(e.relatedTarget)||!(e.ctrlKey||e.metaKey))return;
        const href=hrefOf(link);
        if(!/\.md(?:[?#]|$)/i.test(href)||/^(https?:|\/\/)/i.test(href))return;
        leaveLink();tooltip.hidden=true;
        const id=peekId;
        peekTimer=setTimeout(()=>{
            if(!link.isConnected)return;
            const rect=link.getBoundingClientRect();peekCard=box(document.body,'fx floating peek','<b></b><article></article>');
            peekCard.style.left=Math.max(4,Math.min(innerWidth-415,rect.left))+'px';
            peekCard.style.top=(rect.bottom+325<innerHeight?rect.bottom+4:Math.max(4,rect.top-320))+'px';
            peekCard.onmouseenter=()=>clearTimeout(leaveTimer);peekCard.onmouseleave=leaveLink;
            send('peek',p.n,{id,href});
        },300);
    });
    p.root.addEventListener('mouseout',e=>{
        const link=e.target.closest(linkSelector);
        if(link&&!link.contains(e.relatedTarget))leaveTimer=setTimeout(leaveLink,230);
    });
}
panes.slice(1).forEach(localFeatures);
window.addEventListener('keyup',e=>{if(['Control','Meta','Escape'].includes(e.key))leaveLink()});
window.addEventListener('blur',leaveLink);
async function prepareOutput(p,m){
    const paper=document.createElement('section');paper.id='paperOutput';document.body.append(paper);
    for(const [key,v] of Object.entries(appearance.printTokens||{}))paper.style.setProperty('--'+key,v);
    const delay=ms=>new Promise(r=>setTimeout(r,ms));
    try{
        await preview(p,paper,value(p));
        const article=paper.firstChild;
        if(!article)throw Error('无法渲染文档');
        for(let i=0;i<75&&article.querySelector('.language-mermaid:not(:has(svg)),.language-math:not(:has(.katex))');i++)await delay(80);
        await Promise.race([Promise.allSettled([document.fonts.ready,...Array.from(article.querySelectorAll('img'),im=>im.decode())]),delay(3500)]);
        await delay(100);
        for(const block of article.querySelectorAll('blockquote')){
            const head=block.querySelector('p');
            if(head?.firstChild?.nodeType===3)head.firstChild.data=head.firstChild.data.replace(/^\[!(NOTE|TIP|CAUTION|IMPORTANT|WARNING)\]/i,'$1');
        }
        if(m.payload.pdf){send('reply',p.n,{id:m.id});return}
        for(const el of article.querySelectorAll('svg:not(.katex svg)')){
            const img=new Image(),bounds=el.getBoundingClientRect();
            img.src='data:image/svg+xml;charset=utf-8,'+encodeURIComponent(new XMLSerializer().serializeToString(el));
            try{
                await img.decode();const canvas=document.createElement('canvas');
                canvas.width=Math.max(1,bounds.width*2);canvas.height=Math.max(1,bounds.height*2);
                canvas.getContext('2d').drawImage(img,0,0,canvas.width,canvas.height);
                img.src=canvas.toDataURL();img.width=Math.round(bounds.width);el.replaceWith(img);
            }catch{}
        }
        for(const el of article.querySelectorAll('img')){
            try{
                if(el.src.startsWith('data:')||el.src.startsWith(p.base))continue;
                const canvas=document.createElement('canvas');canvas.width=el.naturalWidth;canvas.height=el.naturalHeight;
                canvas.getContext('2d').drawImage(el,0,0);el.src=canvas.toDataURL();
            }catch{}
        }
        for(const el of article.querySelectorAll('button,script,style,.katex-mathml'))el.remove();
        const props=['font-family','font-size','font-style','font-weight','color','background-color','text-align','border','padding','vertical-align','white-space','text-decoration','line-height'];
        for(const el of article.querySelectorAll('*')){
            const style=getComputedStyle(el);el.style.cssText+=props.map(k=>k+':'+style.getPropertyValue(k)).join(';');
        }
        send('reply',p.n,{id:m.id,text:article.innerText,html:article.innerHTML});
    }catch(e){paper.remove();send('reply',p.n,{id:m.id,error:String(e)})}
}
host.addEventListener('message',({data:m})=>{
    const p=panes[m.pane];
    switch(m.type){
    case 'palette':palette(p);break;
    case 'auto':
        automatic=m.enabled;
        for(const pane of panes.slice(1)){pane.autoLabel();pane.schedule(!pane.dot.hidden)}
        break;
    case 'autoDone':
        p.saved=m.text.replace(/\r\n?/g,'\n');
        dirty(p,value(p)!==p.saved);if(p.dot.hidden)p.hint('已自动保存');break;
    case 'conflict':
        p.banner.firstChild.textContent=m.missing?'磁盘文件已删除或暂时无法读取':'磁盘文件已被外部修改';
        p.banner.hidden=false;break;
    case 'resolved':p.banner.hidden=true;break;
    case 'hint':p.hint(m.text);break;
    case 'output':prepareOutput(p,m);break;
    case 'outputEnd':document.getElementById('paperOutput')?.remove();break;
    case 'peeked':
        if(!peekCard||peekId!==m.id)return;
        peekCard.firstChild.textContent=m.name;
        Vditor.preview(peekCard.lastChild,m.text,{...options(),cdn,lang:'zh_CN',anchor:0,render:{media:{enable:false}},transform:html=>{
            const t=document.createElement('template');t.innerHTML=html;
            t.content.querySelectorAll('style,script,img,video,audio,form,iframe,object,embed,link,meta,base').forEach(el=>el.remove());
            return t.innerHTML;
        }}).catch(()=>leaveLink());peekCard.hidden=false;break;
    }
});
if(window.Vditor&&window.Lute)send('ready');else fail('Vditor 离线资源加载失败');
