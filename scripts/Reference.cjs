// Developer-only fixture generator. Reads boardgames in memory, never changes its tree.
const { readFileSync, writeFileSync } = require("node:fs");
const { resolve } = require("node:path");
const root = resolve(process.argv[2] || "../boardgames");
const load = require("node:module").createRequire(resolve(root, "package.json"));
const ts = load("typescript");
const src = resolve(root, "src").replaceAll("\\","/");
load.extensions[".ts"] = (mod, filename) => {
  const text = readFileSync(filename, "utf8").replaceAll("@/", src + "/");
  mod._compile(ts.transpileModule(text, { compilerOptions: {
    target: ts.ScriptTarget.ES2022, module: ts.ModuleKind.CommonJS,
  }}).outputText, filename);
};
const plugin = name => load(src + "/game-engine/plugins/texas-holdem/" + name);
const { createRng } = load(src + "/game-engine/core/rng");
const { createHoldemState, applyHoldemAction, validateHoldemAction, continueHoldemMatch } = plugin("rules");
const { projectHoldemView } = plugin("projectView");
const { createAggressiveHoldemSeat } = plugin("mockSeat");
const { createHoldemObserver } = plugin("observations");
const { cardIndex, combinations } = plugin("localEquity");
const { buildRanges } = plugin("ranges");
const { evaluate } = plugin("value");
const { solveRiverRanges } = plugin("riverSolver");
const { potOdds } = plugin("ui/odds");

async function replay(seed, n, mode) {
  const playerIds = Array.from({length:n}, (_,i) => "p:" + i);
  const rng = createRng(String(seed));
  const observer = createHoldemObserver();
  const cfg = {playerIds, playerNames:{}, startingStack:20000, bigBlind:200, smallBlind:100};
  let state = createHoldemState(cfg,{rng});
  const hands = [];
  for(let number=1;number<=3;number++){
    if(number>1){
      if(state.players.some(p=>!p.stack)) break;
      state = continueHoldemMatch(state,{rng});
    }
    const steps = [];
    while(state.phase === "playing"){
      let i = state.toActIndex, id = state.players[i].id;
      const v = projectHoldemView(state,id), ctx = observer.snapshot();
      const bot = createAggressiveHoldemSeat(id, {onRecovery: reason => {if (reason !== "range-conflict") throw Error(reason)}});
      const {action:recommend} = await bot.think(v,{localContext:ctx});
      const raise = v.legal.find(a=>a.type==="raise")?.toAmount || 0;
      const step = {i, street:v.street, pot:v.potTotal, call:v.you.toCall, raise,
        odds:potOdds(v).contestable, ai:recommend.type, amount:recommend.payload.toAmount || 0};
      if (number===1 && !steps.some(s=>s.ev && s.street===v.street)){
        const board = v.board.map(cardIndex), hole = v.you.hole.map(cardIndex);
        const ranges = buildRanges(v,board,hole,ctx);
        const targets = raise ? [raise] : [];
        const e = await evaluate(v,board,hole,ranges,targets,false,"reference");
        step.ev = [e.samples,e.equity,e.passive,e.candidates[0]?.ev ?? 0];
      }
      let action = recommend;
      if (mode !== "ai") {
        action = {playerId:id,type:v.you.toCall?"call":"check",payload:{}};
        const first = !steps.some(s=>s.street===v.street);
        if(mode === "pressure" && first && raise && v.street!=="turn")
          action = {playerId:id,type:"raise",payload:{toAmount:Math.min(v.you.stack+v.you.streetBet,raise*2)}};
        if (mode==="jam" && steps.length===0) action = {playerId:id,type:"raise",payload:{toAmount:v.you.stack+v.you.streetBet}};
      }
      if(validateHoldemAction(state,action)!==true) throw Error("invalid");
      step.action = action.type; step.to = action.payload.toAmount || 0;
      steps.push(step);
      const outcome = applyHoldemAction(state,action);
      observer.record(v,action,outcome.events,steps.length,"human");
      state = outcome.state;
    }
    hands.push({button:state.buttonIndex, hole:state.players.map(p=>p.hole.map(cardIndex)),
      board:state.board.map(cardIndex),steps, stacks:state.players.map(p=>p.stack),
      pots:state.pots.map(p=>p.amount), awards:playerIds.map(id=>state.lastAward.amounts[id]||0)});
  }
  return {seed,n,hands};
}

(async () => {
  const deals = [];
  for(const n of [2,3,4,5,6]) for(const [i,mode] of ["flat","pressure","ai","jam"].entries())
    deals.push(await replay(n*100+i,n,mode));
  const board=[1,10,19,27,43];
  const solve=await solveRiverRanges(board,100,75,1.4,.85);
  const policy=combinations(board).map((c,i)=>[solve.betFrequency[i],solve.callFrequency[i]]);
  const charts = load(src + "/lib/texas-holdem/strategy").POSITION_TABLES;
  writeFileSync(resolve(__dirname,"../tests/StardewHoldem.Tests/reference.json"),
    JSON.stringify({charts,board,policy,deals})+"\n");
  console.log("Generated",deals.length,"tables and",policy.length,"river strategies");
})();
